using System;
using System.Globalization;
using System.IO;
using System.Text;

namespace Bwerenzahca.Text.Bon;

/// <summary>
/// BON テキストの書き出し設定
/// </summary>
public sealed class BonWriterOptions {

	/// <summary>
	/// 改行とインデントを入れて整形するなら true。
	/// false なら空白を入れずに1行で書く
	/// </summary>
	public bool Indented { get; init; }

	/// <summary>
	/// 整形時の1段分のインデント。空白文字（U+0001～U+0020）だけからなる文字列
	/// </summary>
	public string IndentText { get; init; } = "\t";

	/// <summary>
	/// 整形時の改行コード。<c>"\n"</c> または <c>"\r\n"</c>
	/// </summary>
	public string NewLine { get; init; } = "\n";

	/// <summary>
	/// ストリームに書く前に、書き出せない値（NaN・無限大、U+0000 を含む文字列など）がないか検査するなら true。
	/// 検査で見つかればストリームに何も書かずに例外を投げる。
	/// false なら検査せずに書き始め、書き出せない値に出会った時点で例外を投げる（それまでの内容はストリームに残る）。
	/// 既定は false
	/// </summary>
	/// <remarks>
	/// ソースジェネレーターが生成する <c>SerializeBon</c> などの、ストリームへ直接書くメソッドで使う。
	/// 検査では値をもう一度たどるため、書き出しの時間はおよそ倍になる。
	/// <see cref="BonWriter"/> は常に全体を組み立ててから書くため、この設定によらず失敗時には何も書かない
	/// </remarks>
	public bool ValidateBeforeWrite { get; init; }

	internal void Validate() {
		ArgumentNullException.ThrowIfNull(IndentText, nameof(IndentText));
		ArgumentNullException.ThrowIfNull(NewLine, nameof(NewLine));
		foreach (var c in IndentText) {
			if (c is < '\u0001' or > ' ') {
				throw new ArgumentException("インデントには空白文字（U+0001～U+0020）だけを使えます。", nameof(IndentText));
			}
		}
		if (NewLine is not ("\n" or "\r\n")) {
			throw new ArgumentException("改行コードは \"\\n\" または \"\\r\\n\" です。", nameof(NewLine));
		}
	}
}

/// <summary>
/// BON テキストを書き出す。
/// トップレベルの値は <see cref="BonRecord"/> または <see cref="BonRecordArray"/> でなければならない（仕様 2章）。
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>スキーマは親のスキーマで定義済みなら値側に書かない（6.3）。型注釈のないフィールドでは値の直前に書く（6.1）</item>
/// <item>論理値は <c>t</c> / <c>f</c>、小数は指数表記を使わず必ず小数点を含めて書く（<c>24.0</c>、<c>-0.0</c>）</item>
/// <item>レコード末尾の null は <c>,</c> ごと省略する。コメントは書かない</item>
/// <item>書き出せない値（NaN・無限大、U+0000 や対になっていないサロゲートを含む文字列など）は
/// <see cref="ArgumentException"/>。その場合は何も書き出さない</item>
/// </list>
/// </remarks>
public static class BonWriter {

	private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	/// <summary>
	/// 値を BON テキストに変換する
	/// </summary>
	/// <exception cref="ArgumentException">トップレベルに置けない値、または書き出せない値を含む</exception>
	public static string Write(IBonValue value, BonWriterOptions? options = null) {
		ArgumentNullException.ThrowIfNull(value);
		options ??= new BonWriterOptions();
		options.Validate();
		var writer = new BonTextWriter(options);
		writer.WriteDocument(value);
		return writer.ToString();
	}

	/// <summary>
	/// 値を BON テキストとして <see cref="TextWriter"/> に書く。ライターは閉じない
	/// </summary>
	/// <exception cref="ArgumentException">トップレベルに置けない値、または書き出せない値を含む</exception>
	public static void Write(TextWriter writer, IBonValue value, BonWriterOptions? options = null) {
		ArgumentNullException.ThrowIfNull(writer);
		writer.Write(Write(value, options));
	}

	/// <summary>
	/// 値を BON テキストとして UTF-8（BOM なし）でストリームに書く。ストリームは閉じない
	/// </summary>
	/// <exception cref="ArgumentException">トップレベルに置けない値、または書き出せない値を含む</exception>
	public static void Write(Stream stream, IBonValue value, BonWriterOptions? options = null) {
		ArgumentNullException.ThrowIfNull(stream);
		stream.Write(Utf8NoBom.GetBytes(Write(value, options)));
	}

	/// <summary>
	/// 値を BON テキストとして UTF-8（BOM なし）のファイルに書く。既存のファイルは上書きする
	/// </summary>
	/// <exception cref="ArgumentException">トップレベルに置けない値、または書き出せない値を含む</exception>
	public static void WriteFile(string path, IBonValue value, BonWriterOptions? options = null) {
		ArgumentNullException.ThrowIfNull(path);
		var text = Write(value, options);
		File.WriteAllText(path, text, Utf8NoBom);
	}
}

/// <summary>
/// 値の木をたどって <see cref="BonEmitter"/> で文字列に組み立てる
/// </summary>
internal sealed class BonTextWriter {

	private readonly StringWriter text = new(CultureInfo.InvariantCulture);
	private readonly BonEmitter emitter;

	public BonTextWriter(BonWriterOptions options) {
		emitter = new BonEmitter(text, options);
	}

	public override string ToString() => text.ToString();

	internal void WriteDocument(IBonValue value) {
		switch (value) {
		case BonRecord record:
			emitter.WriteSchema(record.Schema);
			WriteRecord(record);
			break;
		case BonRecordArray records:
			emitter.WriteSchema(records.Schema);
			WriteRecordArray(records);
			break;
		default:
			throw new ArgumentException("トップレベルの値はレコードまたはレコード配列です。", nameof(value));
		}
		emitter.EndDocument();
	}

	/// <summary>
	/// <c>{...}</c> を書く。末尾の null は <see cref="BonEmitter"/> が省略する（仕様 5.1.1）
	/// </summary>
	private void WriteRecord(BonRecord record) {
		emitter.BeginRecord();
		for (var i = 0; i < record.Count; i++) {
			if (record[i] is { } value) {
				WriteFieldValue(record.Schema[i], value);
			} else {
				emitter.WriteNull();
			}
		}
		emitter.EndRecord();
	}

	/// <summary>
	/// フィールドの値を書く。スキーマは親で定義されていなければ値側に書く（仕様 6.1、6.3）
	/// </summary>
	private void WriteFieldValue(BonField field, IBonValue value) {
		switch (field.Kind, value) {
		case (BonFieldKind.Untyped, IBonScalarValue scalar):
			WriteScalar(scalar);
			return;
		case (BonFieldKind.Untyped, BonRecord record):
			emitter.WriteSchema(record.Schema);
			WriteRecord(record);
			return;
		case (BonFieldKind.Untyped, BonRecordArray records):
			emitter.WriteSchema(records.Schema);
			WriteRecordArray(records);
			return;
		case (BonFieldKind.Untyped, BonScalarArray scalars):
			WriteScalarArray(scalars, scalars.ElementType);
			return;
		case (BonFieldKind.Scalar, IBonScalarValue scalar) when BonValueTypes.GetType(scalar) == field.Type:
			WriteScalar(scalar);
			return;
		case (BonFieldKind.Record, BonRecord record) when record.Schema.Equals(field.Schema):
			WriteRecord(record);
			return;
		case (BonFieldKind.RecordArray, BonRecordArray records) when records.Schema.Equals(field.Schema):
			WriteRecordArray(records);
			return;
		case (BonFieldKind.ScalarArray, BonScalarArray scalars):
			// 親が要素の型を指定していれば値側には書かない（仕様 6.4）
			WriteScalarArray(scalars, field.Type is null ? scalars.ElementType : null);
			return;
		}
		throw new ArgumentException($"フィールド {field.Name} の値が定義と一致しません。", nameof(value));
	}

	/// <summary>
	/// レコード配列の <c>[...]</c> を書く。スキーマは呼び出し側で書く
	/// </summary>
	private void WriteRecordArray(BonRecordArray records) {
		emitter.BeginRecordArray();
		foreach (var record in records) {
			WriteRecord(record);
		}
		emitter.EndRecordArray();
	}

	/// <summary>
	/// スカラー配列の <c>[@T {...} ...]</c> を書く
	/// </summary>
	/// <param name="annotation">配列の先頭に書く型注釈。書かないなら null</param>
	private void WriteScalarArray(BonScalarArray scalars, BonScalarType? annotation) {
		emitter.BeginScalarArray(annotation);
		foreach (var item in scalars) {
			if (item is null) {
				emitter.WriteNull();
			} else {
				WriteScalar(item);
			}
		}
		emitter.EndScalarArray();
	}

	private void WriteScalar(IBonScalarValue value) {
		switch (value.BonType) {
		case BonType.Bool:
			emitter.WriteBool(value.ToBool());
			break;
		case BonType.Int:
			emitter.WriteInt(value.ToLong());
			break;
		case BonType.UInt:
			emitter.WriteUInt(value.ToULong());
			break;
		case BonType.Float:
			emitter.WriteFloat(value.ToDouble());
			break;
		case BonType.String:
			emitter.WriteString(value.ToStr());
			break;
		default:
			throw new ArgumentException("未対応の値型です。", nameof(value));
		}
	}
}
