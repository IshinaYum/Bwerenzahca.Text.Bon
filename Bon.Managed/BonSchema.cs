using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace Bwerenzahca.Text.Bon;

/// <summary>
/// 型注釈で指定できる型（仕様 4.1）
/// </summary>
public enum BonScalarType {

	/// <summary>論理値（型コード B）</summary>
	Bool,

	/// <summary>整数（型コード I）。64ビット符号付き</summary>
	Int,

	/// <summary>符号なし整数（型コード U）。64ビット符号なし</summary>
	UInt,

	/// <summary>小数（型コード F）</summary>
	Float,

	/// <summary>文字列（型コード S）</summary>
	String,
}

/// <summary>
/// <see cref="BonScalarType"/> と型コードの変換
/// </summary>
public static class BonTypeCode {

	/// <summary>
	/// 型を型コードに変換する
	/// </summary>
	/// <param name="type">型</param>
	/// <returns>型コード（B, I, U, F, S のいずれか）</returns>
	public static char ToCode(this BonScalarType type) {
		return type switch {
			BonScalarType.Bool => 'B',
			BonScalarType.Int => 'I',
			BonScalarType.UInt => 'U',
			BonScalarType.Float => 'F',
			BonScalarType.String => 'S',
			_ => throw new ArgumentOutOfRangeException(nameof(type), type, "未定義の型です。"),
		};
	}

	/// <summary>
	/// 型コードを型に変換する。型コードは大文字の B, I, U, F, S のみ
	/// </summary>
	/// <param name="code">型コード</param>
	/// <param name="type">変換した型</param>
	/// <returns>型コードとして正しければ true</returns>
	public static bool TryParse(char code, out BonScalarType type) {
		switch (code) {
		case 'B': type = BonScalarType.Bool; return true;
		case 'I': type = BonScalarType.Int; return true;
		case 'U': type = BonScalarType.UInt; return true;
		case 'F': type = BonScalarType.Float; return true;
		case 'S': type = BonScalarType.String; return true;
		default: type = default; return false;
		}
	}
}

/// <summary>
/// フィールド定義の種類（仕様 4章）
/// </summary>
public enum BonFieldKind {

	/// <summary>型注釈も入れ子スキーマもないフィールド（<c>name</c>）</summary>
	Untyped,

	/// <summary>型注釈のあるフィールド（<c>name@T</c>）</summary>
	Scalar,

	/// <summary>レコードの入れ子スキーマを持つフィールド（<c>name&lt;...&gt;</c>）</summary>
	Record,

	/// <summary>レコード配列の入れ子スキーマを持つフィールド（<c>name[...]</c>）</summary>
	RecordArray,

	/// <summary>スカラー配列のフィールド（<c>name[@T]</c> または <c>name[]</c>）</summary>
	ScalarArray,
}

/// <summary>
/// スキーマのフィールド定義。不変オブジェクト。
/// 型注釈と入れ子スキーマの排他は、生成用の静的メソッドで保証する。
/// </summary>
public sealed class BonField: IEquatable<BonField> {

	private BonField(string name, BonFieldKind kind, BonScalarType? type, BonSchema? schema) {
		ValidateName(name);
		Name = name;
		Kind = kind;
		Type = type;
		Schema = schema;
	}

	/// <summary>
	/// フィールド名
	/// </summary>
	public string Name { get; }

	/// <summary>
	/// フィールド定義の種類
	/// </summary>
	public BonFieldKind Kind { get; }

	/// <summary>
	/// 型注釈。<see cref="BonFieldKind.Scalar"/> ではフィールドの型、
	/// <see cref="BonFieldKind.ScalarArray"/> では要素の型（<c>name[]</c> なら null）。
	/// それ以外の種類では常に null
	/// </summary>
	public BonScalarType? Type { get; }

	/// <summary>
	/// 入れ子スキーマ。<see cref="BonFieldKind.Record"/> ではレコードのスキーマ、
	/// <see cref="BonFieldKind.RecordArray"/> では要素のレコードのスキーマ。
	/// それ以外の種類では常に null
	/// </summary>
	public BonSchema? Schema { get; }

	/// <summary>
	/// 型注釈も入れ子スキーマもないフィールド <c>name</c> を作る
	/// </summary>
	public static BonField Untyped(string name) {
		return new BonField(name, BonFieldKind.Untyped, null, null);
	}

	/// <summary>
	/// 型注釈のあるフィールド <c>name@T</c> を作る
	/// </summary>
	public static BonField Scalar(string name, BonScalarType type) {
		return new BonField(name, BonFieldKind.Scalar, CheckType(type), null);
	}

	/// <summary>
	/// レコードの入れ子スキーマを持つフィールド <c>name&lt;...&gt;</c> を作る
	/// </summary>
	public static BonField Record(string name, BonSchema schema) {
		ArgumentNullException.ThrowIfNull(schema);
		return new BonField(name, BonFieldKind.Record, null, schema);
	}

	/// <summary>
	/// レコード配列の入れ子スキーマを持つフィールド <c>name[...]</c> を作る
	/// </summary>
	public static BonField RecordArray(string name, BonSchema schema) {
		ArgumentNullException.ThrowIfNull(schema);
		return new BonField(name, BonFieldKind.RecordArray, null, schema);
	}

	/// <summary>
	/// スカラー配列のフィールドを作る。
	/// 要素の型を指定すれば <c>name[@T]</c>、null なら <c>name[]</c> となる
	/// </summary>
	public static BonField ScalarArray(string name, BonScalarType? elementType = null) {
		return new BonField(name, BonFieldKind.ScalarArray, elementType is { } t ? CheckType(t) : null, null);
	}

	/// <summary>
	/// フィールド名として正しいか調べる（仕様 3.5）。
	/// 1文字以上で、各文字が ASCII の <c>-</c>, <c>0-9</c>, <c>_</c>, <c>A-Z</c>, <c>a-z</c>
	/// または U+0100 以降の文字であれば正しい。
	/// </summary>
	/// <remarks>
	/// 文字種は UTF-16 コード単位ごとに判定する（仕様 10.1 で未確定）。
	/// </remarks>
	public static bool IsValidName(string? name) {
		if (string.IsNullOrEmpty(name)) {
			return false;
		}
		foreach (var c in name) {
			if (!IsNameChar(c)) {
				return false;
			}
		}
		return true;
	}

	private static bool IsNameChar(char c) {
		return c >= 'Ā'
			|| c == '-' || c == '_'
			|| (c >= '0' && c <= '9')
			|| (c >= 'A' && c <= 'Z')
			|| (c >= 'a' && c <= 'z');
	}

	private static void ValidateName(string name) {
		ArgumentNullException.ThrowIfNull(name);
		if (!IsValidName(name)) {
			throw new ArgumentException($"フィールド名として使えない文字列です: \"{name}\"", nameof(name));
		}
	}

	private static BonScalarType CheckType(BonScalarType type) {
		if (!Enum.IsDefined(type)) {
			throw new ArgumentOutOfRangeException(nameof(type), type, "未定義の型です。");
		}
		return type;
	}

	/// <summary>
	/// BON のフィールド定義の表記を追加する
	/// </summary>
	internal void AppendTo(StringBuilder sb) {
		sb.Append(Name);
		switch (Kind) {
		case BonFieldKind.Scalar:
			sb.Append('@').Append(Type!.Value.ToCode());
			break;
		case BonFieldKind.Record:
			Schema!.AppendTo(sb, '<', '>');
			break;
		case BonFieldKind.RecordArray:
			Schema!.AppendTo(sb, '[', ']');
			break;
		case BonFieldKind.ScalarArray:
			sb.Append('[');
			if (Type is { } t) {
				sb.Append('@').Append(t.ToCode());
			}
			sb.Append(']');
			break;
		}
	}

	/// <summary>
	/// BON のフィールド定義の表記（<c>name@I</c>、<c>name&lt;a, b&gt;</c> など）を返す
	/// </summary>
	public override string ToString() {
		var sb = new StringBuilder();
		AppendTo(sb);
		return sb.ToString();
	}

	/// <summary>
	/// 名前・種類・型注釈・入れ子スキーマがすべて等しければ true
	/// </summary>
	public bool Equals(BonField? other) {
		if (other is null) {
			return false;
		}
		if (ReferenceEquals(this, other)) {
			return true;
		}
		return string.Equals(Name, other.Name, StringComparison.Ordinal)
			&& Kind == other.Kind
			&& Type == other.Type
			&& Equals(Schema, other.Schema);
	}

	public override bool Equals(object? obj) {
		return Equals(obj as BonField);
	}

	public override int GetHashCode() {
		return HashCode.Combine(StringComparer.Ordinal.GetHashCode(Name), Kind, Type, Schema);
	}
}

/// <summary>
/// スキーマ（フィールド定義の並び）。不変オブジェクト。
/// フィールドが1つ以上あり、フィールド名が重複しないことを保証する。
/// </summary>
public sealed class BonSchema: IReadOnlyList<BonField>, IEquatable<BonSchema> {

	private readonly BonField[] fields;
	private readonly Dictionary<string, int> indexByName;

	/// <summary>
	/// フィールド定義を並べてスキーマを作る
	/// </summary>
	/// <exception cref="ArgumentException">フィールドがない、またはフィールド名が重複している</exception>
	public BonSchema(params BonField[] fields)
		: this((IEnumerable<BonField>)fields) {
	}

	/// <summary>
	/// フィールド定義を並べてスキーマを作る
	/// </summary>
	/// <exception cref="ArgumentException">フィールドがない、またはフィールド名が重複している</exception>
	public BonSchema(IEnumerable<BonField> fields) {
		ArgumentNullException.ThrowIfNull(fields);
		this.fields = [.. fields];
		if (this.fields.Length == 0) {
			throw new ArgumentException("空のスキーマは作れません。", nameof(fields));
		}
		indexByName = new Dictionary<string, int>(this.fields.Length, StringComparer.Ordinal);
		for (var i = 0; i < this.fields.Length; i++) {
			var field = this.fields[i];
			if (field is null) {
				throw new ArgumentException($"{i} 番目のフィールドが null です。", nameof(fields));
			}
			if (!indexByName.TryAdd(field.Name, i)) {
				throw new ArgumentException($"フィールド名が重複しています: \"{field.Name}\"", nameof(fields));
			}
		}
	}

	/// <summary>
	/// フィールドの数
	/// </summary>
	public int Count => fields.Length;

	/// <summary>
	/// 位置でフィールド定義を取得する
	/// </summary>
	public BonField this[int index] => fields[index];

	/// <summary>
	/// 名前でフィールド定義を取得する
	/// </summary>
	/// <exception cref="KeyNotFoundException">その名前のフィールドがない</exception>
	public BonField this[string name] {
		get {
			if (TryGetField(name, out var field)) {
				return field;
			}
			throw new KeyNotFoundException($"フィールドがありません: \"{name}\"");
		}
	}

	/// <summary>
	/// フィールドの位置を返す。ない場合は -1
	/// </summary>
	public int IndexOf(string name) {
		ArgumentNullException.ThrowIfNull(name);
		return indexByName.TryGetValue(name, out var index) ? index : -1;
	}

	/// <summary>
	/// その名前のフィールドがあれば true
	/// </summary>
	public bool Contains(string name) {
		return IndexOf(name) >= 0;
	}

	/// <summary>
	/// 名前でフィールド定義を取得する
	/// </summary>
	public bool TryGetField(string name, [System.Diagnostics.CodeAnalysis.MaybeNullWhen(false)] out BonField field) {
		var index = IndexOf(name);
		field = index >= 0 ? fields[index] : null;
		return field is not null;
	}

	public IEnumerator<BonField> GetEnumerator() {
		return ((IEnumerable<BonField>)fields).GetEnumerator();
	}

	IEnumerator IEnumerable.GetEnumerator() {
		return GetEnumerator();
	}

	internal void AppendTo(StringBuilder sb, char open, char close) {
		sb.Append(open);
		for (var i = 0; i < fields.Length; i++) {
			if (i > 0) {
				sb.Append(", ");
			}
			fields[i].AppendTo(sb);
		}
		sb.Append(close);
	}

	/// <summary>
	/// BON のスキーマの表記（<c>&lt;a@I, b[@S], c&lt;x, y&gt;&gt;</c> など）を返す
	/// </summary>
	public override string ToString() {
		var sb = new StringBuilder();
		AppendTo(sb, '<', '>');
		return sb.ToString();
	}

	/// <summary>
	/// フィールド定義が同じ順序ですべて等しければ true
	/// </summary>
	public bool Equals(BonSchema? other) {
		if (other is null) {
			return false;
		}
		if (ReferenceEquals(this, other)) {
			return true;
		}
		return fields.AsSpan().SequenceEqual(other.fields);
	}

	public override bool Equals(object? obj) {
		return Equals(obj as BonSchema);
	}

	public override int GetHashCode() {
		var hash = new HashCode();
		foreach (var field in fields) {
			hash.Add(field);
		}
		return hash.ToHashCode();
	}
}
