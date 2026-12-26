using Microsoft.CodeAnalysis;

namespace Bwerenzahca.Text.Bon.Generator;

/// <summary>
/// ジェネレーターが報告するビルドエラー（specs/sourceGenerate.md の一覧と対応）。
/// BON 読み込み時のエラーコード（specs/errors.md の BON001～）とは別の番号体系
/// </summary>
internal static class BonDiagnostics {

	public static readonly DiagnosticDescriptor NotPartial = new("BONGEN001", "partial が必要です",
		"{0} に変換コードを生成するには、{1} を partial にしてください", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor ConflictingAttributes = new("BONGEN002", "DataMember と IgnoreDataMember の併用",
		"{0} に DataMember と IgnoreDataMember の両方が付いています", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor InvalidFieldName = new("BONGEN003", "BON フィールド名が不正",
		"{0} の DataMember.Name \"{1}\" は BON のフィールド名に使えません", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor DuplicateFieldName = new("BONGEN004", "BON フィールド名の重複",
		"{0} の BON フィールド名 \"{1}\" が {2} と重複しています", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor OrderNotSupported = new("BONGEN005", "DataMember.Order は使用不可",
		"{0} の DataMember.Order は使えません", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor UnsupportedType = new("BONGEN006", "未対応の型",
		"{0} で使う型 {1} は BON との変換に対応していません", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor MissingAttribute = new("BONGEN007", "入れ子の型に属性がない",
		"{0} で使う型 {1} に {2} 属性が付いていません", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor CircularReference = new("BONGEN008", "型の循環参照",
		"{0} から {1} 自身が参照されているため、BON のスキーマを作れません", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor NoDefaultConstructor = new("BONGEN009", "インスタンスを作れないクラス",
		"{0} は abstract か、引数なしのコンストラクタがないため FromBon を生成できません", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor NoMembers = new("BONGEN010", "出力対象のメンバーがない",
		"{0} に出力対象のメンバーがないため、BON のスキーマを作れません", Category, DiagnosticSeverity.Error, true);

	public static readonly DiagnosticDescriptor UnsupportedClass = new("BONGEN011", "対象にできないクラス",
		"{0} は static または file のクラスのため、変換コードを生成できません", Category, DiagnosticSeverity.Error, true);

	private const string Category = "Bwerenzahca.Text.Bon";
}
