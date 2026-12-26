using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Bwerenzahca.Text.Bon;

/// <summary>
/// BON テキストを先頭から順に書き出す低水準のライター。主にソースジェネレーターの生成コードから使う。
/// </summary>
/// <remarks>
/// <para>
/// 書式の規則は <see cref="BonWriter"/> と共通。値を1つずつ書いていくと、区切りの <c>,</c>・改行・インデントを自動で入れる。
/// </para>
/// <list type="bullet">
/// <item>レコードの中では、空欄は <see cref="WriteNull"/> で書く。末尾の空欄は <c>,</c> ごと省略する（仕様 5.1.1）</item>
/// <item>値の前にスキーマを書くときは、<see cref="WriteSchema"/> の直後に <see cref="BeginRecord"/> または <see cref="BeginRecordArray"/> を呼ぶ（仕様 6.1）</item>
/// <item>レコード配列の要素はレコードだけ、スカラー配列の要素はスカラー値または空欄だけ</item>
/// <item>書き出せない値（NaN・無限大、U+0000 や対になっていないサロゲートを含む文字列）は <see cref="ArgumentException"/>。
/// その値は書かないが、それまでに書いた内容は出力先に残る。残したくないなら <see cref="BonWriterOptions.ValidateBeforeWrite"/> を使う</item>
/// <item>呼び出し順の誤り（対応しない End、配列に置けない値など）は <see cref="InvalidOperationException"/></item>
/// </list>
/// </remarks>
public sealed class BonEmitter {

	private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private enum Context {
		Document,
		Record,
		RecordArray,
		ScalarArray,
	}

	private sealed class Frame(Context context) {
		public Context Context { get; } = context;
		/// <summary>これまでに書いた要素（レコードでは空欄を含むフィールド）の数</summary>
		public int Count;
		/// <summary>レコードで、まだ書いていない区切り <c>,</c> の数（空欄が続いている間たまる）</summary>
		public int PendingCommas;
	}

	private readonly TextWriter writer;
	private readonly bool indented;
	private readonly Stack<Frame> frames = new();
	/// <summary>入れ子のレコード配列の深さ。インデントの段数に使う</summary>
	private int arrayDepth;
	/// <summary>直前に値の前のスキーマを書いた（次の Begin は新しい要素として数えない）</summary>
	private bool afterSchema;

	/// <summary>
	/// <paramref name="writer"/> に書き出すライターを作る。<paramref name="writer"/> は閉じない
	/// </summary>
	/// <exception cref="ArgumentException">オプションの値が不正</exception>
	public BonEmitter(TextWriter writer, BonWriterOptions? options = null) {
		ArgumentNullException.ThrowIfNull(writer);
		options ??= new BonWriterOptions();
		options.Validate();
		this.writer = writer;
		Options = options;
		indented = options.Indented;
		frames.Push(new Frame(Context.Document));
	}

	/// <summary>書き出しの設定</summary>
	public BonWriterOptions Options { get; }

	#region まとめて書く

	/// <summary>
	/// <paramref name="write"/> で組み立てた BON テキストを UTF-8（BOM なし）でストリームに書く。ストリームは閉じない
	/// </summary>
	/// <remarks>
	/// <see cref="BonWriterOptions.ValidateBeforeWrite"/> が true なら、先に出力なしで <paramref name="write"/> を一度実行して検査し、
	/// 書き出せない値があればストリームに何も書かずに例外を投げる（<paramref name="write"/> は2回呼ばれる）
	/// </remarks>
	public static void Write(Stream stream, BonWriterOptions? options, Action<BonEmitter> write) {
		ArgumentNullException.ThrowIfNull(stream);
		ArgumentNullException.ThrowIfNull(write);
		options ??= new BonWriterOptions();
		if (options.ValidateBeforeWrite) {
			Run(TextWriter.Null, options, write);
		}
		using var textWriter = new StreamWriter(stream, Utf8NoBom, bufferSize: -1, leaveOpen: true);
		Run(textWriter, options, write);
	}

	/// <summary>
	/// <paramref name="write"/> で組み立てた BON テキストを文字列で返す
	/// </summary>
	/// <remarks>
	/// 例外のときは文字列を返さないため、<see cref="BonWriterOptions.ValidateBeforeWrite"/> の指定によらず事前の検査はしない
	/// </remarks>
	public static string WriteToString(BonWriterOptions? options, Action<BonEmitter> write) {
		ArgumentNullException.ThrowIfNull(write);
		using var textWriter = new StringWriter(CultureInfo.InvariantCulture);
		Run(textWriter, options, write);
		return textWriter.ToString();
	}

	private static void Run(TextWriter textWriter, BonWriterOptions? options, Action<BonEmitter> write) {
		var emitter = new BonEmitter(textWriter, options);
		write(emitter);
		emitter.EndDocument();
	}

	/// <summary>
	/// 文書の終わりを書く（整形時は末尾の改行）。開いたままのレコード・配列があれば <see cref="InvalidOperationException"/>
	/// </summary>
	public void EndDocument() {
		if (frames.Count != 1 || afterSchema) {
			throw new InvalidOperationException("閉じていないレコードまたは配列があります。");
		}
		if (indented) {
			writer.Write(Options.NewLine);
		}
	}

	#endregion

	#region スキーマ

	/// <summary>
	/// 値の前に置くスキーマ <c>&lt;...&gt;</c> を書く。続けて <see cref="BeginRecord"/> または <see cref="BeginRecordArray"/> を呼ぶ
	/// </summary>
	public void WriteSchema(BonSchema schema) {
		ArgumentNullException.ThrowIfNull(schema);
		var frame = Current;
		if (frame.Context is Context.RecordArray or Context.ScalarArray) {
			throw new InvalidOperationException("配列の要素の前にスキーマは書けません。");
		}
		BeforeValue(frame);
		WriteSchemaBody(schema, '<', '>');
		afterSchema = true;
	}

	private void WriteSchemaBody(BonSchema schema, char open, char close) {
		writer.Write(open);
		for (var i = 0; i < schema.Count; i++) {
			if (i > 0) {
				WriteComma();
			}
			WriteField(schema[i]);
		}
		writer.Write(close);
	}

	private void WriteField(BonField field) {
		writer.Write(field.Name);
		switch (field.Kind) {
		case BonFieldKind.Scalar:
			writer.Write('@');
			writer.Write(field.Type!.Value.ToCode());
			break;
		case BonFieldKind.Record:
			WriteSchemaBody(field.Schema!, '<', '>');
			break;
		case BonFieldKind.RecordArray:
			WriteSchemaBody(field.Schema!, '[', ']');
			break;
		case BonFieldKind.ScalarArray:
			writer.Write('[');
			if (field.Type is { } type) {
				writer.Write('@');
				writer.Write(type.ToCode());
			}
			writer.Write(']');
			break;
		}
	}

	#endregion

	#region レコード・配列

	/// <summary>レコードの <c>{</c> を書く</summary>
	public void BeginRecord() {
		var frame = Current;
		if (frame.Context == Context.ScalarArray) {
			throw new InvalidOperationException("スカラー配列の要素にレコードは置けません。");
		}
		BeforeValue(frame);
		writer.Write('{');
		frames.Push(new Frame(Context.Record));
	}

	/// <summary>レコードの <c>}</c> を書く。末尾の空欄は省略する</summary>
	public void EndRecord() {
		Pop(Context.Record);
		writer.Write('}');
	}

	/// <summary>レコード配列の <c>[</c> を書く。要素は <see cref="BeginRecord"/> で書く</summary>
	public void BeginRecordArray() {
		var frame = Current;
		if (frame.Context is Context.RecordArray or Context.ScalarArray) {
			throw new InvalidOperationException("配列の要素に配列は置けません。");
		}
		BeforeValue(frame);
		writer.Write('[');
		frames.Push(new Frame(Context.RecordArray));
		arrayDepth++;
	}

	/// <summary>レコード配列の <c>]</c> を書く</summary>
	public void EndRecordArray() {
		var frame = Pop(Context.RecordArray);
		arrayDepth--;
		if (indented && frame.Count > 0) {
			WriteNewLine(arrayDepth);
		}
		writer.Write(']');
	}

	/// <summary>
	/// スカラー配列の <c>[</c> を書く。要素はスカラー値または <see cref="WriteNull"/> で書く
	/// </summary>
	/// <param name="annotation">配列の先頭に書く型注釈 <c>@T</c>。親のスキーマで型を指定済みなら null</param>
	public void BeginScalarArray(BonScalarType? annotation = null) {
		var frame = Current;
		if (frame.Context is Context.RecordArray or Context.ScalarArray) {
			throw new InvalidOperationException("配列の要素に配列は置けません。");
		}
		if (afterSchema) {
			throw new InvalidOperationException("スキーマの後にスカラー配列は置けません。");
		}
		BeforeValue(frame);
		writer.Write('[');
		var array = new Frame(Context.ScalarArray);
		if (annotation is { } type) {
			writer.Write('@');
			writer.Write(type.ToCode());
			array.Count = 1;  // 型注釈の後の要素は整形時に空白で区切る
		}
		frames.Push(array);
	}

	/// <summary>スカラー配列の <c>]</c> を書く</summary>
	public void EndScalarArray() {
		Pop(Context.ScalarArray);
		writer.Write(']');
	}

	#endregion

	#region スカラー値

	/// <summary>空欄を書く。レコードのフィールドまたはスカラー配列の要素で使う</summary>
	public void WriteNull() {
		var frame = Current;
		switch (frame.Context) {
		case Context.Record:
			if (afterSchema) {
				throw new InvalidOperationException("スキーマの後に空欄は置けません。");
			}
			if (frame.Count > 0) {
				frame.PendingCommas++;
			}
			frame.Count++;
			break;
		case Context.ScalarArray:
			BeginScalarItem(frame);
			writer.Write('}');
			break;
		default:
			throw new InvalidOperationException("空欄はレコードのフィールドかスカラー配列の要素にだけ置けます。");
		}
	}

	/// <summary>論理値 <c>t</c> / <c>f</c> を書く</summary>
	public void WriteBool(bool value) {
		var inArray = BeginScalar();
		writer.Write(value ? 't' : 'f');
		EndScalar(inArray);
	}

	/// <summary>整数を書く</summary>
	public void WriteInt(long value) {
		var inArray = BeginScalar();
		writer.Write(value.ToString(CultureInfo.InvariantCulture));
		EndScalar(inArray);
	}

	/// <summary>符号なし整数を書く</summary>
	public void WriteUInt(ulong value) {
		var inArray = BeginScalar();
		writer.Write(value.ToString(CultureInfo.InvariantCulture));
		EndScalar(inArray);
	}

	/// <summary>
	/// 小数を指数表記なしで、往復変換できる最短の桁数で書く。小数点は必ず含める（仕様 3.4）
	/// </summary>
	/// <exception cref="ArgumentException">NaN または無限大</exception>
	public void WriteFloat(double value) {
		var text = FormatDouble(value);
		var inArray = BeginScalar();
		writer.Write(text);
		EndScalar(inArray);
	}

	/// <summary>
	/// 文字列を <c>"</c> で囲んで書く。null なら空欄を書く
	/// </summary>
	/// <exception cref="ArgumentException">U+0000 または対になっていないサロゲートを含む</exception>
	public void WriteString(string? value) {
		if (value is null) {
			WriteNull();
			return;
		}
		ValidateString(value);
		var inArray = BeginScalar();
		writer.Write('"');
		writer.Write(value.Replace("\"", "\"\""));
		writer.Write('"');
		EndScalar(inArray);
	}

	/// <summary>
	/// 小数を BON の表記にする（仕様 3.4）
	/// </summary>
	private static string FormatDouble(double value) {
		if (!double.IsFinite(value)) {
			throw new ArgumentException($"NaN や無限大は書き出せません: {value}", nameof(value));
		}
		var text = value.ToString("R", CultureInfo.InvariantCulture);
		var negative = text.StartsWith('-');
		if (negative) {
			text = text[1..];
		}
		var exponent = 0;
		var e = text.IndexOfAny(['E', 'e']);
		if (e >= 0) {
			exponent = int.Parse(text.AsSpan(e + 1), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
			text = text[..e];
		}
		var dot = text.IndexOf('.');
		var digits = dot >= 0 ? string.Concat(text.AsSpan(0, dot), text.AsSpan(dot + 1)) : text;
		var point = (dot >= 0 ? dot : text.Length) + exponent;
		var sb = new StringBuilder(digits.Length + 4);
		if (negative) {
			sb.Append('-');
		}
		if (point <= 0) {
			sb.Append("0.").Append('0', -point).Append(digits);
		} else if (point >= digits.Length) {
			sb.Append(digits).Append('0', point - digits.Length).Append(".0");
		} else {
			sb.Append(digits, 0, point).Append('.').Append(digits, point, digits.Length - point);
		}
		return sb.ToString();
	}

	private static void ValidateString(string value) {
		for (var i = 0; i < value.Length; i++) {
			var c = value[i];
			if (c == '\0') {
				throw new ArgumentException("U+0000 を含む文字列は書き出せません。", nameof(value));
			}
			if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1])) {
				i++;
			} else if (char.IsSurrogate(c)) {
				throw new ArgumentException("対になっていないサロゲートを含む文字列は書き出せません。", nameof(value));
			}
		}
	}

	/// <returns>スカラー配列の要素なら true（値の後に <c>}</c> を書く）</returns>
	private bool BeginScalar() {
		var frame = Current;
		switch (frame.Context) {
		case Context.Record:
			if (afterSchema) {
				throw new InvalidOperationException("スキーマの後にスカラー値は置けません。");
			}
			BeforeValue(frame);
			return false;
		case Context.ScalarArray:
			BeginScalarItem(frame);
			return true;
		default:
			throw new InvalidOperationException("スカラー値はレコードのフィールドかスカラー配列の要素にだけ置けます。");
		}
	}

	private void EndScalar(bool inArray) {
		if (inArray) {
			writer.Write('}');
		}
	}

	private void BeginScalarItem(Frame frame) {
		if (indented && frame.Count > 0) {
			writer.Write(' ');
		}
		frame.Count++;
		writer.Write('{');
	}

	#endregion

	#region 区切り

	private Frame Current => frames.Peek();

	/// <summary>
	/// 新しい値の前の区切りを書く
	/// </summary>
	private void BeforeValue(Frame frame) {
		if (afterSchema) {
			// スキーマと値で1つの要素
			afterSchema = false;
			return;
		}
		switch (frame.Context) {
		case Context.Record:
			if (frame.Count > 0) {
				frame.PendingCommas++;
			}
			for (; frame.PendingCommas > 0; frame.PendingCommas--) {
				WriteComma();
			}
			break;
		case Context.RecordArray:
			if (indented) {
				WriteNewLine(arrayDepth);
			}
			break;
		}
		frame.Count++;
	}

	private Frame Pop(Context context) {
		if (afterSchema || Current.Context != context) {
			throw new InvalidOperationException("開始と終了の対応が正しくありません。");
		}
		return frames.Pop();
	}

	private void WriteComma() {
		writer.Write(indented ? ", " : ",");
	}

	private void WriteNewLine(int level) {
		writer.Write(Options.NewLine);
		for (var i = 0; i < level; i++) {
			writer.Write(Options.IndentText);
		}
	}

	#endregion
}
