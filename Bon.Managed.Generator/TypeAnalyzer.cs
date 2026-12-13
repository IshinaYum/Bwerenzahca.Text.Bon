using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Bwerenzahca.Text.Bon.Generator;

/// <summary>
/// 属性の付いたクラスを調べ、対象メンバーと診断を集める。
/// </summary>
/// <param name="typeLocation">クラス名の位置</param>
/// <param name="forWrite">書き出し（ToBon）なら true、読み込み（FromBon）なら false</param>
internal sealed class TypeAnalyzer(Compilation compilation, INamedTypeSymbol type, Location typeLocation, bool forWrite) {
	private const string DataMemberName = "System.Runtime.Serialization.DataMemberAttribute";
	private const string IgnoreDataMemberName = "System.Runtime.Serialization.IgnoreDataMemberAttribute";

	private static readonly SymbolDisplayFormat TypeFormat = SymbolDisplayFormat.FullyQualifiedFormat
		.AddMiscellaneousOptions(SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

	private readonly List<DiagnosticInfo> diagnostics = [];

	public IReadOnlyList<DiagnosticInfo> Diagnostics => diagnostics;

	/// <summary>対象メンバーと、その型の変換方法。順序は継承元が先</summary>
	public List<(MemberModel Member, ValueModel Value)> Analyze() {
		CheckDeclaration();
		var members = CollectMembers(type, report: true);
		CheckDuplicateNames(members);

		var result = new List<(MemberModel, ValueModel)>();
		foreach (var member in members) {
			if (!(forWrite ? IsWritable(member) : IsReadable(member))) {
				continue;
			}
			if (CreateValue(member.Type, out var problem) is not { } value) {
				if (problem.MissingAttribute) {
					Report(BonDiagnostics.MissingAttribute, member.Symbol, Display(member.Symbol), problem.Type, forWrite ? "ToBon" : "FromBon");
				} else {
					Report(BonDiagnostics.UnsupportedType, member.Symbol, Display(member.Symbol), problem.Type);
				}
			} else if (forWrite && ReachesSelf(value)) {
				Report(BonDiagnostics.CircularReference, member.Symbol, Display(member.Symbol), Display(type));
			} else {
				result.Add((member, value));
			}
		}

		if (forWrite && diagnostics.Count == 0 && result.Count == 0) {
			ReportType(BonDiagnostics.NoMembers, Display(type));
		}
		if (!forWrite && !type.IsStatic && (type.IsAbstract || !type.InstanceConstructors.Any(static c => c.Parameters.IsEmpty))) {
			ReportType(BonDiagnostics.NoDefaultConstructor, Display(type));
		}
		return result;
	}

	private static string Display(ISymbol symbol) => symbol is ITypeSymbol
		? symbol.ToDisplayString(SymbolDisplayFormat.MinimallyQualifiedFormat)
		: $"{Display(symbol.ContainingType)}.{symbol.Name}";

	private void ReportType(DiagnosticDescriptor descriptor, params string[] arguments)
		=> diagnostics.Add(DiagnosticInfo.Create(descriptor, typeLocation, arguments));

	private void Report(DiagnosticDescriptor descriptor, ISymbol member, params string[] arguments) {
		// 継承元のメンバーの問題は、生成しようとしているクラスの位置に報告する
		var location = SymbolEqualityComparer.Default.Equals(member.ContainingType, type)
			? member.Locations.FirstOrDefault(static l => l.IsInSource) : null;
		diagnostics.Add(DiagnosticInfo.Create(descriptor, location ?? typeLocation, arguments));
	}

	private void CheckDeclaration() {
		if (type.IsStatic || type.IsFileLocal) {
			ReportType(BonDiagnostics.UnsupportedClass, Display(type));
		}
		for (var t = type; t is not null; t = t.ContainingType) {
			var isPartial = t.DeclaringSyntaxReferences.Any(static r =>
				r.GetSyntax() is TypeDeclarationSyntax syntax && syntax.Modifiers.Any(SyntaxKind.PartialKeyword));
			if (!isPartial) {
				ReportType(BonDiagnostics.NotPartial, Display(type), Display(t));
			}
		}
	}

	#region メンバー

	private List<MemberModel> CollectMembers(INamedTypeSymbol target, bool report) {
		var chain = new Stack<INamedTypeSymbol>();
		for (var t = target; t is not null && t.SpecialType != SpecialType.System_Object; t = t.BaseType) {
			chain.Push(t);
		}
		var members = new List<MemberModel>();
		foreach (var symbol in chain.SelectMany(static t => t.GetMembers()).Where(IsDataMember)) {
			var model = CreateMember(target, symbol, report);
			if (symbol is IPropertySymbol { OverriddenProperty: { } overridden }) {
				// override は継承元と同じメンバーなので、位置を保って置き換える
				var index = members.FindIndex(m => SymbolEqualityComparer.Default.Equals(m.Symbol, overridden));
				if (index >= 0) {
					if (model is null) {
						members.RemoveAt(index);
					} else {
						members[index] = model;
					}
					continue;
				}
			} else {
				for (var i = 0; i < members.Count; i++) {
					if (members[i].Symbol.Name == symbol.Name) {
						members[i] = members[i] with { IsHidden = true };
					}
				}
			}
			if (model is not null) {
				members.Add(model);
			}
		}
		return members;
	}

	private static bool IsDataMember(ISymbol symbol) => !symbol.IsStatic && !symbol.IsImplicitlyDeclared && symbol switch {
		IFieldSymbol field => field.AssociatedSymbol is null,
		IPropertySymbol property => property.Parameters.IsEmpty && property.ExplicitInterfaceImplementations.IsEmpty,
		_ => false,
	};

	/// <returns>対象外のメンバー、またはエラーのあるメンバーなら null</returns>
	private MemberModel? CreateMember(INamedTypeSymbol target, ISymbol symbol, bool report) {
		// 継承元の private など、生成コードから見えないメンバーは対象外
		if (!compilation.IsSymbolAccessibleWithin(symbol, target, target)
			|| (symbol.DeclaredAccessibility == Accessibility.Private && !SymbolEqualityComparer.Default.Equals(symbol.ContainingType, target))) {
			return null;
		}
		var (dataMember, ignore) = FindAttributes(symbol);
		if (dataMember is not null && ignore) {
			if (report) {
				Report(BonDiagnostics.ConflictingAttributes, symbol, Display(symbol));
			}
			return null;
		}
		if (ignore || (dataMember is null && symbol.DeclaredAccessibility != Accessibility.Public)) {
			return null;
		}
		string? explicitName = null;
		if (dataMember is not null) {
			foreach (var argument in dataMember.NamedArguments) {
				if (argument.Key == "Name") {
					explicitName = argument.Value.Value as string;
				} else if (argument.Key == "Order" && report) {
					Report(BonDiagnostics.OrderNotSupported, symbol, Display(symbol));
				}
			}
		}
		if (explicitName is not null && (explicitName.Length == 0 || !explicitName.All(IsNameChar))) {
			if (report) {
				Report(BonDiagnostics.InvalidFieldName, symbol, Display(symbol), explicitName);
			}
			return null;
		}
		var name = explicitName ?? string.Concat(symbol.Name.Select(static c => IsNameChar(c) ? c : '_'));
		return new MemberModel(symbol, name, IsHidden: false);
	}

	/// <remarks>override にどちらの属性もなければ、継承元の宣言の属性に従う</remarks>
	private static (AttributeData? DataMember, bool Ignore) FindAttributes(ISymbol symbol) {
		for (var current = symbol; current is not null; current = (current as IPropertySymbol)?.OverriddenProperty) {
			var dataMember = FindAttribute(current, DataMemberName);
			var ignore = FindAttribute(current, IgnoreDataMemberName) is not null;
			if (dataMember is not null || ignore) {
				return (dataMember, ignore);
			}
		}
		return (null, false);
	}

	public static AttributeData? FindAttribute(ISymbol symbol, string fullName)
		=> symbol.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == fullName);

	// BonField.IsValidName と同じ規則（仕様 3.5）
	private static bool IsNameChar(char c) => c is >= 'Ā' or '-' or '_'
		or (>= '0' and <= '9') or (>= 'A' and <= 'Z') or (>= 'a' and <= 'z');

	private void CheckDuplicateNames(List<MemberModel> members) {
		var seen = new Dictionary<string, MemberModel>();
		foreach (var member in members) {
			if (seen.TryGetValue(member.FieldName, out var previous)) {
				Report(BonDiagnostics.DuplicateFieldName, member.Symbol, Display(member.Symbol), member.FieldName, Display(previous.Symbol));
			} else {
				seen.Add(member.FieldName, member);
			}
		}
	}

	private bool IsWritable(MemberModel member)
		=> member.Symbol is IFieldSymbol || (member.Getter is { } getter && compilation.IsSymbolAccessibleWithin(getter, type, type));

	private bool IsReadable(MemberModel member) => member.Symbol is IFieldSymbol field
		? !field.IsReadOnly
		: member.Setter is { } setter && compilation.IsSymbolAccessibleWithin(setter, type, type);

	#endregion

	#region 値の型

	/// <param name="Type">変換できない型</param>
	/// <param name="MissingAttribute">属性を付ければ変換できるクラスなら true</param>
	private readonly record struct Problem(string Type, bool MissingAttribute);

	private ValueModel? CreateValue(ITypeSymbol valueType, out Problem problem) {
		if (CreateItem(valueType, out problem) is { } item) {
			return item;
		}
		var typeName = valueType.ToDisplayString(TypeFormat);
		var allowNull = AllowsNull(valueType);

		if (GetElementType(valueType) is { } elementType) {
			return CreateItem(elementType, out problem) is { } element
				? new ListModel(typeName, allowNull, element, valueType is IArrayTypeSymbol) : null;
		}
		if (FindDictionary(valueType) is { } dictionary) {
			string concrete;
			if (valueType.TypeKind == TypeKind.Interface) {
				var arguments = dictionary.TypeArguments.Select(static t => t.ToDisplayString(TypeFormat));
				concrete = $"global::System.Collections.Generic.Dictionary<{string.Join(", ", arguments)}>";
			} else if (forWrite || IsCreatable((INamedTypeSymbol)valueType)) {
				concrete = valueType.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(TypeFormat);
			} else {
				problem = new(Display(valueType), false);
				return null;
			}
			if (CreateItem(dictionary.TypeArguments[0], out _) is not ScalarModel key) {
				problem = new(Display(valueType), false);
				return null;
			}
			return CreateValue(dictionary.TypeArguments[1], out problem) is { } value
				? new DictionaryModel(typeName, allowNull, key, value, concrete) : null;
		}
		return null;
	}

	/// <summary>配列の要素にできる型（スカラーまたはオブジェクト）を調べる</summary>
	private ValueModel? CreateItem(ITypeSymbol valueType, out Problem problem) {
		problem = default;
		var typeName = valueType.ToDisplayString(TypeFormat);
		var isNullableValue = valueType.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T;
		var underlying = isNullableValue ? ((INamedTypeSymbol)valueType).TypeArguments[0] : valueType;
		var allowNull = isNullableValue || AllowsNull(valueType);

		if (GetScalar(underlying) is { } scalar) {
			return new ScalarModel(typeName, allowNull, scalar.ScalarType, scalar.Reader, scalar.Conversion);
		}
		if (underlying is INamedTypeSymbol { TypeKind: TypeKind.Class } named) {
			if (HasConverter(named)) {
				return new ObjectModel(typeName, allowNull, named,
					named.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(TypeFormat));
			}
			problem = new(Display(named), MissingAttribute: named.Locations.Any(static l => l.IsInSource));
			return null;
		}
		problem = new(Display(valueType), false);
		return null;
	}

	// 注釈のない（nullable 無効の）参照型は null を受け入れる
	private static bool AllowsNull(ITypeSymbol t) => t.IsReferenceType && t.NullableAnnotation != NullableAnnotation.NotAnnotated;

	private static bool IsCreatable(INamedTypeSymbol t) => !t.IsAbstract
		&& t.InstanceConstructors.Any(static c => c.Parameters.IsEmpty && c.DeclaredAccessibility == Accessibility.Public);

	/// <summary>属性が付いているか、生成コードと同じインターフェースを自分で実装していれば true</summary>
	private bool HasConverter(INamedTypeSymbol t) {
		var (attribute, converter) = forWrite
			? (BonGenerator.ToBonAttributeName, "Bwerenzahca.Text.Bon.IBonRecordWriter<TSelf>")
			: (BonGenerator.FromBonAttributeName, "Bwerenzahca.Text.Bon.IFromBon<TSelf>");
		return FindAttribute(t, attribute) is not null
			|| t.AllInterfaces.Any(i => i.ConstructedFrom.ToDisplayString() == converter
				&& SymbolEqualityComparer.Default.Equals(i.TypeArguments[0], t));
	}

	private static ITypeSymbol? GetElementType(ITypeSymbol t) => t switch {
		IArrayTypeSymbol { Rank: 1 } array => array.ElementType,
		INamedTypeSymbol { IsGenericType: true } named when named.ConstructedFrom.ToDisplayString() is
			"System.Collections.Generic.List<T>"
			or "System.Collections.Generic.IList<T>"
			or "System.Collections.Generic.ICollection<T>"
			or "System.Collections.Generic.IEnumerable<T>"
			or "System.Collections.Generic.IReadOnlyList<T>"
			or "System.Collections.Generic.IReadOnlyCollection<T>" => named.TypeArguments[0],
		_ => null,
	};

	private static INamedTypeSymbol? FindDictionary(ITypeSymbol t) {
		if (t is not INamedTypeSymbol { TypeKind: TypeKind.Class or TypeKind.Interface } named) {
			return null;
		}
		if (Is(named, "IDictionary") || Is(named, "IReadOnlyDictionary")) {
			return named;
		}
		return named.TypeKind == TypeKind.Class ? named.AllInterfaces.FirstOrDefault(static i => Is(i, "IDictionary")) : null;

		static bool Is(INamedTypeSymbol i, string name)
			=> i.ConstructedFrom.ToDisplayString() == $"System.Collections.Generic.{name}<TKey, TValue>";
	}

	private static (string ScalarType, string Reader, string Conversion)? GetScalar(ITypeSymbol t) {
		switch (t.SpecialType) {
		case SpecialType.System_Boolean: return ("Bool", "ReadBool", "(bool?){0}");
		case SpecialType.System_SByte: return ("Int", "ReadSByte", "(long?){0}");
		case SpecialType.System_Int16: return ("Int", "ReadInt16", "(long?){0}");
		case SpecialType.System_Int32: return ("Int", "ReadInt32", "(long?){0}");
		case SpecialType.System_Int64: return ("Int", "ReadInt64", "(long?){0}");
		case SpecialType.System_Byte: return ("UInt", "ReadByte", "(ulong?){0}");
		case SpecialType.System_UInt16: return ("UInt", "ReadUInt16", "(ulong?){0}");
		case SpecialType.System_UInt32: return ("UInt", "ReadUInt32", "(ulong?){0}");
		case SpecialType.System_UInt64: return ("UInt", "ReadUInt64", "(ulong?){0}");
		case SpecialType.System_Single: return ("Float", "ReadSingle", "(double?){0}");
		case SpecialType.System_Double: return ("Float", "ReadDouble", "(double?){0}");
		case SpecialType.System_Decimal: return ("Float", "ReadDecimal", "(double?){0}");
		case SpecialType.System_String: return ("String", "ReadString", "{0}");
		}
		if (t.TypeKind == TypeKind.Enum) {
			var name = t.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
			return ("String", $"ReadEnum<{name}>", $"global::Bwerenzahca.Text.Bon.BonSerializationHelper.FormatEnum<{name}>({{0}})");
		}
		return t.OriginalDefinition.ToDisplayString() switch {
			"System.DateOnly" => Text("DateOnly"),
			"System.TimeOnly" => Text("TimeOnly"),
			"System.DateTime" => Text("DateTime"),
			"System.DateTimeOffset" => Text("DateTimeOffset"),
			"System.Guid" => Text("Guid"),
			_ => null,
		};

		static (string, string, string) Text(string name)
			=> ("String", "Read" + name, $"global::Bwerenzahca.Text.Bon.BonSerializationHelper.Format((global::System.{name}?){{0}})");
	}

	#endregion

	#region 循環参照

	/// <summary>値の型からたどって、調べているクラス自身に戻るなら true（入れ子スキーマが無限になる）</summary>
	private bool ReachesSelf(ValueModel value) {
		var visited = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
		var pending = new Stack<ValueModel>();
		pending.Push(value);
		while (pending.Count > 0) {
			switch (pending.Pop()) {
			case ListModel list:
				pending.Push(list.Element);
				break;
			case DictionaryModel dictionary:
				pending.Push(dictionary.Value);
				break;
			case ObjectModel item:
				if (SymbolEqualityComparer.Default.Equals(item.Type.OriginalDefinition, type.OriginalDefinition)) {
					return true;
				}
				if (!visited.Add(item.Type)) {
					break;
				}
				foreach (var member in CollectMembers(item.Type, report: false)) {
					if (CreateValue(member.Type, out _) is { } nested) {
						pending.Push(nested);
					}
				}
				break;
			}
		}
		return false;
	}

	#endregion
}
