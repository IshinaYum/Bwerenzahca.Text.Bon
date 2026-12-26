using System;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Bwerenzahca.Text.Bon.Generator;

/// <summary>入出力対象のフィールド・プロパティ。</summary>
/// <param name="Symbol">最も派生側の宣言</param>
/// <param name="FieldName">BON のフィールド名</param>
/// <param name="IsHidden">派生側の同名メンバーに隠されている</param>
internal sealed record MemberModel(ISymbol Symbol, string FieldName, bool IsHidden) {

	public ITypeSymbol Type => Symbol is IFieldSymbol f ? f.Type : ((IPropertySymbol)Symbol).Type;

	public string NameLiteral => SymbolDisplay.FormatLiteral(FieldName, quote: true);

	public IMethodSymbol? Getter => FindAccessor(static p => p.GetMethod);
	public IMethodSymbol? Setter => FindAccessor(static p => p.SetMethod);

	/// <summary><paramref name="target"/> のこのメンバーを表す式</summary>
	public string Access(string target) {
		if (IsHidden) {
			target = $"(({Symbol.ContainingType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)}){target})";
		}
		return $"{target}.@{Symbol.Name}";
	}

	// override は片方のアクセサーだけを上書きできるため、継承元までたどる
	private IMethodSymbol? FindAccessor(Func<IPropertySymbol, IMethodSymbol?> select) {
		for (var property = Symbol as IPropertySymbol; property is not null; property = property.OverriddenProperty) {
			if (select(property) is { } accessor) {
				return accessor;
			}
		}
		return null;
	}
}
