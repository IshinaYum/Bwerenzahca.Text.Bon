using System.Collections.Generic;
using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Bwerenzahca.Text.Bon.Generator;

/// <summary>
/// <c>ToBonAttribute</c> / <c>FromBonAttribute</c> が付いたクラスに BON 変換コードを生成する。
/// 仕様は specs/sourceGenerate.md を参照。
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class BonGenerator : IIncrementalGenerator {

	// 本体ライブラリを参照できないため、型は完全修飾名の文字列で特定する。
	internal const string ToBonAttributeName = "Bwerenzahca.Text.Bon.ToBonAttribute";
	internal const string FromBonAttributeName = "Bwerenzahca.Text.Bon.FromBonAttribute";

	private const string Bon = "global::Bwerenzahca.Text.Bon.";
	private const string Helper = Bon + "BonSerializationHelper.";
	private const string CompilerServices = "global::System.Runtime.CompilerServices.";

	public void Initialize(IncrementalGeneratorInitializationContext context) {
		Register(context, ToBonAttributeName, forWrite: true);
		Register(context, FromBonAttributeName, forWrite: false);
	}

	private static void Register(IncrementalGeneratorInitializationContext context, string attributeName, bool forWrite) {
		// 結果は等値比較できる値だけで持ち、生成コードが変わらない編集では出力をやり直さない
		var results = context.SyntaxProvider.ForAttributeWithMetadataName(
			attributeName,
			static (node, _) => node is ClassDeclarationSyntax or RecordDeclarationSyntax,
			(ctx, _) => Generate(ctx, forWrite)).WithTrackingName(forWrite ? "ToBon" : "FromBon");

		context.RegisterSourceOutput(results, static (spc, result) => {
			foreach (var diagnostic in result.Diagnostics) {
				spc.ReportDiagnostic(diagnostic.ToDiagnostic());
			}
			if (result.Source is not null) {
				spc.AddSource(result.HintName, result.Source);
			}
		});
	}

	private static GenerationResult Generate(GeneratorAttributeSyntaxContext ctx, bool forWrite) {
		var type = (INamedTypeSymbol)ctx.TargetSymbol;
		var location = ((TypeDeclarationSyntax)ctx.TargetNode).Identifier.GetLocation();
		var analyzer = new TypeAnalyzer(ctx.SemanticModel.Compilation, type, location, forWrite);
		var members = analyzer.Analyze();
		IEnumerable<DiagnosticInfo> diagnostics = analyzer.Diagnostics;

		string? source = null;
		if (analyzer.Diagnostics.Count == 0) {
			source = forWrite ? ToBonSource(type, ctx.Attributes[0], members) : FromBonSource(type, members);
		} else if (!forWrite && TypeAnalyzer.FindAttribute(type, ToBonAttributeName) is not null) {
			// 両方の属性が付いていれば、共通の診断は ToBon 側だけで報告する
			var writer = new TypeAnalyzer(ctx.SemanticModel.Compilation, type, location, forWrite: true);
			writer.Analyze();
			diagnostics = diagnostics.Except(writer.Diagnostics);
		}
		return new(HintName(type, forWrite), source, new(diagnostics.ToArray()));
	}

	private static string HintName(INamedTypeSymbol type, bool forWrite) {
		var name = type.MetadataName;
		for (var outer = type.ContainingType; outer is not null; outer = outer.ContainingType) {
			name = $"{outer.MetadataName}.{name}";
		}
		if (!type.ContainingNamespace.IsGlobalNamespace) {
			name = $"{type.ContainingNamespace.ToDisplayString()}.{name}";
		}
		// 予約語に付く @ はファイル名に使えない
		return $"{name.Replace('`', '_').Replace("@", "")}.{(forWrite ? "ToBon" : "FromBon")}.g.cs";
	}

	#region ToBon

	private static string ToBonSource(INamedTypeSymbol type, AttributeData attribute, List<(MemberModel Member, ValueModel Value)> members) {
		var self = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
		var writer = $"{Bon}IBonRecordWriter<{self}>";
		var interfaces = new List<string>();
		var body = new StringBuilder();

		if (IsEnabled(attribute, "GenSerializeBon")) {
			interfaces.Add(Bon + "ISerializableBon");
			body.Append($"public {New("GenSerializeBon")}void SerializeBon(global::System.IO.Stream outStream, bool withSchema, {Bon}BonWriterOptions? options = null)\n");
			body.Append($"\t=> {Helper}Serialize<{self}>(outStream, this, withSchema, options);\n\n");
		}
		if (IsEnabled(attribute, "GenToBonString")) {
			body.Append($"public {New("GenToBonString")}string ToBonString(bool withSchema, {Bon}BonWriterOptions? options = null)\n");
			body.Append($"\t=> {Helper}SerializeToString<{self}>(this, withSchema, options);\n\n");
		}
		if (IsEnabled(attribute, "GenToBon")) {
			interfaces.Add(Bon + "IToBon");
			body.Append($"public {New("GenToBon")}{Bon}BonRecord ToBon({Bon}BonSchema? schema) => {Helper}ToBon<{self}>(this, schema);\n\n");
			body.Append($"public {New("GenToBon")}{Bon}BonSchema MakeBonSchema() => {Helper}SchemaOf<{self}>();\n\n");
		}
		interfaces.Add(writer);

		body.Append($"private static {Bon}BonSchema? __bonSchema;\n\n");
		body.Append($"static {Bon}BonSchema {writer}.Schema => __bonSchema ??= new {Bon}BonSchema(\n");
		body.Append(string.Join(",\n", members.Select(static m => "\t" + m.Value.FieldDefinition(m.Member.NameLiteral)))).Append(");\n\n");

		body.Append($"static void {writer}.WriteRecord({Bon}BonEmitter emitter, {self} value) {{\n");
		body.Append("\temitter.BeginRecord();\n");
		foreach (var (member, value) in members) {
			body.Append($"\t{value.Write("emitter", member.Access("value"), 0)};\n");
		}
		body.Append("\temitter.EndRecord();\n}\n\n");

		body.Append($"static {Bon}BonRecord {writer}.ToRecord({self} value, {Bon}BonSchema schema) => new {Bon}BonRecord(schema, new {Bon}IBonValue?[] {{\n");
		for (var i = 0; i < members.Count; i++) {
			body.Append($"\t{members[i].Value.ToValue(members[i].Member.Access("value"), $"schema[{i}]", 0)},\n");
		}
		body.Append("});\n");

		return Wrap(type, interfaces, body.ToString());

		// 継承元でも同じメソッドを生成していれば、隠すことを明示する
		string New(string property) => BaseTypes(type)
			.Select(static t => TypeAnalyzer.FindAttribute(t, ToBonAttributeName))
			.Any(a => a is not null && IsEnabled(a, property)) ? "new " : "";
	}

	private static bool IsEnabled(AttributeData attribute, string property) {
		foreach (var argument in attribute.NamedArguments) {
			if (argument.Key == property) {
				return argument.Value.Value is true;
			}
		}
		return property == "GenSerializeBon";  // ToBonAttribute の既定値
	}

	#endregion

	#region FromBon

	private static string FromBonSource(INamedTypeSymbol type, List<(MemberModel Member, ValueModel Value)> members) {
		var self = type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
		var accessors = new StringBuilder();
		var body = new StringBuilder();
		var hides = BaseTypes(type).Any(static t => TypeAnalyzer.FindAttribute(t, FromBonAttributeName) is not null);

		body.Append($"public static {(hides ? "new " : "")}{self} FromBon({Bon}IBonValue value) {{\n");
		body.Append($"\tvar record = {Helper}AsRecord(value);\n");
		if (HasRequiredMembers(type)) {
			// required メンバーがあると new T() と書けない。BON にないフィールドは既定値のままにする
			body.Append("\tvar result = Create();\n");
			accessors.Append($"\n\t[{CompilerServices}UnsafeAccessor({CompilerServices}UnsafeAccessorKind.Constructor)]\n");
			accessors.Append($"\tstatic extern {self} Create();\n");
		} else {
			body.Append($"\tvar result = new {self}();\n");
		}
		for (var i = 0; i < members.Count; i++) {
			var (member, value) = members[i];
			var read = value.Read($"f{i}", member.NameLiteral, 0);
			body.Append($"\tif ({Helper}TryGetField(record, {member.NameLiteral}, out var f{i})) {{\n");
			if (member.Setter is { IsInitOnly: true } setter) {
				// init はオブジェクトの作成後に C# の構文では代入できない
				body.Append($"\t\tSet{i}(result, {read});\n");
				var target = setter.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
				accessors.Append($"\n\t[{CompilerServices}UnsafeAccessor({CompilerServices}UnsafeAccessorKind.Method, Name = \"{setter.MetadataName}\")]\n");
				accessors.Append($"\tstatic extern void Set{i}({target} target, {value.TypeName} value);\n");
			} else {
				body.Append($"\t\t{member.Access("result")} = {read};\n");
			}
			body.Append("\t}\n");
		}
		body.Append("\treturn result;\n").Append(accessors).Append("}\n");
		return Wrap(type, [$"{Bon}IFromBon<{self}>"], body.ToString());
	}

	private static bool HasRequiredMembers(INamedTypeSymbol type) => BaseTypes(type).Concat([type])
		.SelectMany(static t => t.GetMembers())
		.Any(static m => m is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true });

	#endregion

	#region 共通

	private static IEnumerable<INamedTypeSymbol> BaseTypes(INamedTypeSymbol type) {
		for (var t = type.BaseType; t is not null; t = t.BaseType) {
			yield return t;
		}
	}

	/// <summary>名前空間と、型を囲む partial 宣言で包む</summary>
	private static string Wrap(INamedTypeSymbol type, IEnumerable<string> interfaces, string body) {
		var headers = new Stack<string>();
		for (var t = type; t is not null; t = t.ContainingType) {
			var bases = ReferenceEquals(t, type) ? ": " + string.Join(", ", interfaces) : "";
			headers.Push($"partial {Keyword(t)} {t.ToDisplayString(DeclarationFormat)}{bases}");
		}
		if (!type.ContainingNamespace.IsGlobalNamespace) {
			headers.Push("namespace " + type.ContainingNamespace.ToDisplayString(
				SymbolDisplayFormat.FullyQualifiedFormat.WithGlobalNamespaceStyle(SymbolDisplayGlobalNamespaceStyle.Omitted)));
		}

		var sb = new StringBuilder("// <auto-generated/>\n#nullable enable\n#pragma warning disable\n\n");
		var level = 0;
		foreach (var header in headers) {
			sb.Append('\t', level++).Append(header).Append(" {\n");
		}
		foreach (var line in body.TrimEnd('\n').Split('\n')) {
			if (line.Length > 0) {
				sb.Append('\t', level).Append(line);
			}
			sb.Append('\n');
		}
		while (level > 0) {
			sb.Append('\t', --level).Append("}\n");
		}
		return sb.ToString();
	}

	private static readonly SymbolDisplayFormat DeclarationFormat = new(
		genericsOptions: SymbolDisplayGenericsOptions.IncludeTypeParameters,
		miscellaneousOptions: SymbolDisplayMiscellaneousOptions.EscapeKeywordIdentifiers);

	private static string Keyword(INamedTypeSymbol type) => type switch {
		{ TypeKind: TypeKind.Interface } => "interface",
		{ TypeKind: TypeKind.Struct, IsRecord: true } => "record struct",
		{ TypeKind: TypeKind.Struct } => "struct",
		{ IsRecord: true } => "record",
		_ => "class",
	};

	#endregion
}
