using Microsoft.CodeAnalysis;

namespace Bwerenzahca.Text.Bon.Generator;

/// <summary>
/// メンバー・要素の型に応じた変換コード（式）を作る。
/// </summary>
/// <param name="typeName">null 許容の指定を含む完全修飾の型名</param>
/// <param name="allowNull">読み込みで null を受け入れるなら true</param>
internal abstract class ValueModel(string typeName, bool allowNull) {
	protected const string Bon = "global::Bwerenzahca.Text.Bon.";
	protected const string Helper = Bon + "BonSerializationHelper.";

	public string TypeName { get; } = typeName;

	/// <summary><c>BonField</c> を作る式</summary>
	public abstract string FieldDefinition(string nameLiteral);

	/// <summary><c>BonEmitter</c> に値を書く式</summary>
	/// <param name="depth">ラムダ式の入れ子の深さ。引数名を重複させないために使う</param>
	public abstract string Write(string emitter, string value, int depth);

	/// <summary><c>IBonValue?</c> を作る式</summary>
	public abstract string ToValue(string value, string field, int depth);

	/// <summary><c>IBonValue?</c> から読み込む式</summary>
	public string Read(string value, string name, int depth) {
		var read = ReadNullable(value, name, depth);
		return allowNull ? read : $"{Helper}Required({read}, {name})";
	}

	protected abstract string ReadNullable(string value, string name, int depth);
}

/// <param name="scalarType"><c>BonScalarType</c> の名前</param>
/// <param name="reader">読み込みヘルパーの名前</param>
/// <param name="conversion">書き出し前に値へ適用する変換。<c>{0}</c> が値</param>
internal sealed class ScalarModel(string typeName, bool allowNull, string scalarType, string reader, string conversion)
	: ValueModel(typeName, allowNull) {

	public string ScalarType => $"{Bon}BonScalarType.{scalarType}";

	public override string FieldDefinition(string nameLiteral) => $"{Bon}BonField.Scalar({nameLiteral}, {ScalarType})";

	public override string Write(string emitter, string value, int depth)
		=> $"{Helper}Write({emitter}, {string.Format(conversion, value)})";

	public string ToScalarValue(string value) => $"{Helper}ToValue({string.Format(conversion, value)})";

	public override string ToValue(string value, string field, int depth) => ToScalarValue(value);

	protected override string ReadNullable(string value, string name, int depth) => $"{Helper}{reader}({value}, {name})";
}

/// <param name="type">変換コードを持つクラス</param>
/// <param name="bareTypeName">null 許容の指定を含まない型名</param>
internal sealed class ObjectModel(string typeName, bool allowNull, INamedTypeSymbol type, string bareTypeName)
	: ValueModel(typeName, allowNull) {

	public INamedTypeSymbol Type { get; } = type;
	public string BareTypeName { get; } = bareTypeName;

	public string Schema => $"{Helper}SchemaOf<{BareTypeName}>()";

	public override string FieldDefinition(string nameLiteral) => $"{Bon}BonField.Record({nameLiteral}, {Schema})";

	public override string Write(string emitter, string value, int depth)
		=> $"{Helper}WriteRecord<{BareTypeName}>({emitter}, {value})";

	public override string ToValue(string value, string field, int depth)
		=> $"{Helper}ToRecord<{BareTypeName}>({value}, {field})";

	protected override string ReadNullable(string value, string name, int depth)
		=> $"{Helper}ReadObject<{BareTypeName}>({value}, {name})";
}

/// <param name="element">要素。<see cref="ScalarModel"/> か <see cref="ObjectModel"/></param>
internal sealed class ListModel(string typeName, bool allowNull, ValueModel element, bool isArray)
	: ValueModel(typeName, allowNull) {

	public ValueModel Element { get; } = element;

	public override string FieldDefinition(string nameLiteral) => Element is ScalarModel scalar
		? $"{Bon}BonField.ScalarArray({nameLiteral}, {scalar.ScalarType})"
		: $"{Bon}BonField.RecordArray({nameLiteral}, {((ObjectModel)Element).Schema})";

	public override string Write(string emitter, string value, int depth) => Element is ObjectModel item
		? $"{Helper}WriteRecordArray<{item.BareTypeName}>({emitter}, {value})"
		: $"{Helper}WriteScalarArray<{Element.TypeName}>({emitter}, {value}, static (e{depth}, v{depth}) => {Element.Write($"e{depth}", $"v{depth}", depth + 1)})";

	public override string ToValue(string value, string field, int depth) => Element is ScalarModel scalar
		? $"{Helper}ToScalarArray<{Element.TypeName}>({value}, {field}, static v{depth} => {scalar.ToScalarValue($"v{depth}")})"
		: $"{Helper}ToRecordArray<{((ObjectModel)Element).BareTypeName}>({value}, {field})";

	protected override string ReadNullable(string value, string name, int depth)
		=> $"{Helper}{(isArray ? "ReadArray" : "ReadList")}<{Element.TypeName}>({value}, {name}, static (v{depth}, n{depth}) => {Element.Read($"v{depth}", $"n{depth}", depth + 1)})";
}

/// <param name="concreteTypeName">読み込みで作る型の名前</param>
internal sealed class DictionaryModel(string typeName, bool allowNull, ScalarModel key, ValueModel value, string concreteTypeName)
	: ValueModel(typeName, allowNull) {

	public ValueModel Value { get; } = value;

	private string ItemTypes => $"{key.TypeName}, {Value.TypeName}";

	public override string FieldDefinition(string nameLiteral)
		=> $"{Bon}BonField.RecordArray({nameLiteral}, new {Bon}BonSchema({key.FieldDefinition("\"key\"")}, {Value.FieldDefinition("\"value\"")}))";

	public override string Write(string emitter, string value, int depth)
		=> $"{Helper}WriteDictionary<{ItemTypes}>({emitter}, {value}, "
			+ $"static (e{depth}, v{depth}) => {key.Write($"e{depth}", $"v{depth}", depth + 1)}, "
			+ $"static (e{depth}, v{depth}) => {Value.Write($"e{depth}", $"v{depth}", depth + 1)})";

	public override string ToValue(string value, string field, int depth)
		=> $"{Helper}ToDictionary<{ItemTypes}>({value}, {field}, "
			+ $"static (v{depth}, f{depth}) => {key.ToValue($"v{depth}", $"f{depth}", depth + 1)}, "
			+ $"static (v{depth}, f{depth}) => {Value.ToValue($"v{depth}", $"f{depth}", depth + 1)})";

	protected override string ReadNullable(string value, string name, int depth)
		=> $"{Helper}ReadDictionary<{concreteTypeName}, {ItemTypes}>({value}, {name}, "
			+ $"static (v{depth}, n{depth}) => {key.Read($"v{depth}", $"n{depth}", depth + 1)}, "
			+ $"static (v{depth}, n{depth}) => {Value.Read($"v{depth}", $"n{depth}", depth + 1)})";
}
