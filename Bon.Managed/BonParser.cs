using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Unicode;

namespace Bwerenzahca.Text.Bon;

/// <summary>
/// BON の読み込みエラー。<see cref="Code"/> は specs/errors.md のエラーコード（BON001 など）
/// </summary>
public sealed class BonFormatException: FormatException {

	internal BonFormatException(string code, string message, int position, int line, int column)
		: base($"{code}: {message}（{line} 行 {column} 列）") {
		Code = code;
		Position = position;
		Line = line;
		Column = column;
	}

	/// <summary>
	/// エラーコード（BON001～BON026）
	/// </summary>
	public string Code { get; }

	/// <summary>
	/// エラー位置。デコード後の文字列での 0 始まりの UTF-16 コード単位の位置
	/// </summary>
	public int Position { get; }

	/// <summary>
	/// エラー位置の行（1 始まり。LF で改行を数える）
	/// </summary>
	public int Line { get; }

	/// <summary>
	/// エラー位置の列（1 始まり。UTF-16 コード単位で数える）
	/// </summary>
	public int Column { get; }
}

/// <summary>
/// BON テキストを解析する。
/// 戻り値はトップレベルの値で、<see cref="BonRecord"/> または <see cref="BonRecordArray"/> のいずれか。
/// 1か所でもエラーがあれば <see cref="BonFormatException"/> を投げ、部分的な結果は返さない（仕様 7章）。
/// </summary>
public static class BonParser {

	/// <summary>
	/// 文字列を解析する
	/// </summary>
	/// <exception cref="BonFormatException">BON として正しくない</exception>
	public static IBonValue Parse(string text) {
		ArgumentNullException.ThrowIfNull(text);
		return new BonTextParser(text).ParseDocument();
	}

	/// <summary>
	/// UTF-8 のバイト列を解析する。先頭の BOM は読み飛ばす
	/// </summary>
	/// <exception cref="BonFormatException">UTF-8 として読めない、または BON として正しくない</exception>
	public static IBonValue Parse(ReadOnlySpan<byte> utf8) {
		return Parse(DecodeUtf8(utf8));
	}

	/// <summary>
	/// ストリームを終端まで UTF-8 として読み、解析する。ストリームは閉じない
	/// </summary>
	/// <exception cref="BonFormatException">UTF-8 として読めない、または BON として正しくない</exception>
	public static IBonValue Parse(Stream stream) {
		ArgumentNullException.ThrowIfNull(stream);
		using var buffer = new MemoryStream();
		stream.CopyTo(buffer);
		return Parse(buffer.GetBuffer().AsSpan(0, (int)buffer.Length));
	}

	/// <summary>
	/// <see cref="TextReader"/> を終端まで読み、解析する。リーダーは閉じない。
	/// 文字コードの解釈はリーダーに従う
	/// </summary>
	/// <exception cref="BonFormatException">BON として正しくない</exception>
	public static IBonValue Parse(TextReader reader) {
		ArgumentNullException.ThrowIfNull(reader);
		return Parse(reader.ReadToEnd());
	}

	/// <summary>
	/// UTF-8 のテキストファイルを解析する
	/// </summary>
	/// <exception cref="BonFormatException">UTF-8 として読めない、または BON として正しくない</exception>
	public static IBonValue ParseFile(string path) {
		ArgumentNullException.ThrowIfNull(path);
		return Parse(File.ReadAllBytes(path));
	}

	private static string DecodeUtf8(ReadOnlySpan<byte> bytes) {
		var chars = new char[bytes.Length];
		var status = Utf8.ToUtf16(bytes, chars, out _, out var written, replaceInvalidSequences: false, isFinalBlock: true);
		var text = new string(chars, 0, written);
		if (status != OperationStatus.Done) {
			throw BonTextParser.CreateError("BON001", "UTF-8 として読み取れないバイト列があります。", text, text.Length);
		}
		return text;
	}
}

/// <summary>
/// 文字列に対する再帰下降パーサー（仕様 8章）
/// </summary>
internal sealed class BonTextParser {

	private readonly string text;
	private int pos;

	/// <summary>
	/// 直前に読んだものが空白・コメントを前後に置ける記号（&lt; &gt; { } [ ] ,）なら true（仕様 3.1）
	/// </summary>
	private bool afterSymbol = true;

	internal BonTextParser(string text) {
		this.text = text;
		CheckCharacters();
		if (text.Length > 0 && text[0] == '﻿') {
			pos = 1;
		}
	}

	private bool AtEnd => pos >= text.Length;
	private char Peek => text[pos];

	#region 文書

	internal IBonValue ParseDocument() {
		SkipTrivia();
		if (AtEnd || Peek != '<') {
			throw Error("BON013", "ファイルの先頭にスキーマがありません。");
		}
		var schema = ParseSchema();
		SkipTrivia();
		if (AtEnd) {
			throw Error("BON013", "トップレベルの値がありません。");
		}
		IBonValue result = Peek switch {
			'{' => ParseRecord(schema, null),
			'[' => ParseArray(schema, false, null, topLevel: true),
			_ => throw Error("BON005", "スキーマの後にはレコードまたは配列が必要です。"),
		};
		SkipTrivia();
		if (!AtEnd) {
			throw Peek switch {
				'}' or ']' or '>' => Error("BON004", $"対応しない '{Peek}' があります。"),
				',' or '@' => Error("BON005", $"予期しない '{Peek}' があります。"),
				_ => Error("BON014", "トップレベルに値が2つ以上あります。"),
			};
		}
		return result;
	}

	#endregion

	#region スキーマ

	/// <summary>
	/// <c>&lt;...&gt;</c> を読む。現在位置は '&lt;'
	/// </summary>
	private BonSchema ParseSchema() {
		ConsumeSymbol();
		return new BonSchema(ParseFieldList('>'));
	}

	/// <summary>
	/// フィールド定義の並びと閉じ記号を読む
	/// </summary>
	private List<BonField> ParseFieldList(char close) {
		var fields = new List<BonField>();
		var names = new HashSet<string>(StringComparer.Ordinal);
		SkipTrivia();
		if (close == '>' && !AtEnd && Peek == '>') {
			throw Error("BON016", "空のスキーマは書けません。");
		}
		while (true) {
			SkipTrivia();
			var namePos = pos;
			var field = ParseField();
			if (!names.Add(field.Name)) {
				throw Error("BON017", $"フィールド名が重複しています: \"{field.Name}\"", namePos);
			}
			fields.Add(field);
			SkipTrivia();
			if (AtEnd) {
				throw UnclosedError("スキーマ");
			}
			var c = Peek;
			if (c == ',') {
				ConsumeSymbol();
			} else if (c == close) {
				ConsumeSymbol();
				return fields;
			} else if (c is '>' or ']' or '}') {
				throw Error("BON004", $"'{close}' の代わりに '{c}' があります。");
			} else {
				throw Error("BON005", "フィールド定義の区切りに ',' が必要です。");
			}
		}
	}

	private BonField ParseField() {
		if (AtEnd) {
			throw UnclosedError("スキーマ");
		}
		var start = pos;
		ScanToken();
		if (pos == start) {
			throw Error("BON006", "フィールド名がありません。");
		}
		var name = text[start..pos];
		if (!BonField.IsValidName(name)) {
			var bad = start;
			while (BonField.IsValidName(text[bad].ToString())) {
				bad++;
			}
			throw Error("BON006", $"フィールド名に使えない文字があります: \"{name}\"", bad);
		}
		afterSymbol = false;
		var afterName = pos;
		SkipTriviaUnchecked();
		if (pos > afterName && !AtEnd && !IsSymbol(Peek) && Peek != '@') {
			// <a b> のように名前の途中に空白がある（'@' の前の空白は BON002）
			throw Error("BON006", "フィールド名に空白は使えません。", afterName);
		}
		pos = afterName;
		SkipTrivia();
		if (AtEnd) {
			return BonField.Untyped(name);
		}
		switch (Peek) {
		case '@': {
				var type = ParseTypeAnnotation();
				SkipTrivia();
				if (!AtEnd && Peek is '<' or '[') {
					throw Error("BON018", "型注釈と入れ子スキーマは両方書けません。");
				}
				return BonField.Scalar(name, type);
			}
		case '<': {
				var nested = ParseSchema();
				RejectAnnotationAfterNested();
				return BonField.Record(name, nested);
			}
		case '[': {
				ConsumeSymbol();
				SkipTrivia();
				BonField field;
				if (AtEnd) {
					throw UnclosedError("スキーマ");
				} else if (Peek == ']') {
					ConsumeSymbol();
					field = BonField.ScalarArray(name);
				} else if (Peek == '@') {
					var type = ParseTypeAnnotation();
					SkipTrivia();
					ExpectSymbol(']', "スキーマ");
					field = BonField.ScalarArray(name, type);
				} else {
					field = BonField.RecordArray(name, new BonSchema(ParseFieldList(']')));
				}
				RejectAnnotationAfterNested();
				return field;
			}
		default:
			return BonField.Untyped(name);
		}
	}

	private void RejectAnnotationAfterNested() {
		SkipTrivia();
		if (!AtEnd && Peek == '@') {
			throw Error("BON018", "型注釈と入れ子スキーマは両方書けません。");
		}
	}

	/// <summary>
	/// <c>@T</c> を読む。現在位置は '@'
	/// </summary>
	private BonScalarType ParseTypeAnnotation() {
		pos++;
		afterSymbol = false;
		if (AtEnd) {
			throw Error("BON007", "型コードがありません。");
		}
		if (IsTriviaStart(pos)) {
			throw Error("BON002", "'@' と型コードの間に空白やコメントは置けません。");
		}
		var start = pos;
		ScanToken();
		if (pos - start != 1 || !BonTypeCode.TryParse(text[start], out var type)) {
			throw Error("BON007", $"型コードは B, I, U, F, S のいずれかです: \"{text[start..pos]}\"", start);
		}
		return type;
	}

	#endregion

	#region 値

	/// <summary>
	/// レコードの1項目を読む。値がなければ null（仕様 5.1.1）
	/// </summary>
	private IBonValue? ParseValue(BonField field) {
		if (AtEnd) {
			return null;
		}
		var start = pos;
		switch (Peek) {
		case ',' or '}' or ']' or '>':
			return null;
		case '<': {
				if (field.Kind is BonFieldKind.Record or BonFieldKind.RecordArray or BonFieldKind.ScalarArray) {
					throw Error("BON020", $"フィールド {field.Name} のスキーマは親のスキーマで定義済みです。");
				}
				if (field.Kind == BonFieldKind.Scalar) {
					throw TypeMismatch(field, start);
				}
				var schema = ParseSchema();
				SkipTrivia();
				if (AtEnd) {
					throw UnclosedError("レコード");
				}
				return Peek switch {
					'{' => ParseRecord(schema, null),
					'[' => ParseArray(schema, false, null, topLevel: false),
					_ => throw Error("BON005", "スキーマの後にはレコードまたは配列が必要です。"),
				};
			}
		case '{':
			return field.Kind switch {
				BonFieldKind.Record => ParseRecord(field.Schema!, null),
				BonFieldKind.Untyped => throw Error("BON019", "レコードに適用するスキーマがありません。"),
				_ => throw TypeMismatch(field, start),
			};
		case '[':
			return field.Kind switch {
				BonFieldKind.RecordArray => ParseArray(field.Schema, false, null, topLevel: false),
				BonFieldKind.ScalarArray => ParseArray(null, true, field.Type, topLevel: false),
				BonFieldKind.Untyped => ParseArray(null, false, null, topLevel: false),
				_ => throw TypeMismatch(field, start),
			};
		default: {
				var value = ParseScalar(field.Kind == BonFieldKind.Scalar ? field.Type : null);
				if (field.Kind == BonFieldKind.Untyped
					|| (field.Kind == BonFieldKind.Scalar && BonValueTypes.GetType(value) == field.Type)) {
					return value;
				}
				throw TypeMismatch(field, start);
			}
		}
	}

	/// <summary>
	/// <c>{...}</c> を読む。現在位置は '{'。
	/// <paramref name="inferred"/> を渡すと、型注釈のないフィールドの型を配列の要素間で照合する（仕様 4.3）
	/// </summary>
	private BonRecord ParseRecord(BonSchema schema, BonType?[]? inferred) {
		ConsumeSymbol();
		var values = new List<IBonValue?>(schema.Count);
		while (true) {
			SkipTrivia();
			var itemPos = pos;
			if (values.Count >= schema.Count) {
				throw Error("BON024", $"値の数がスキーマのフィールド数（{schema.Count}）を超えています。");
			}
			var field = schema[values.Count];
			var value = ParseValue(field);
			if (value is not null && inferred is not null && field.Kind == BonFieldKind.Untyped) {
				var index = values.Count;
				if (inferred[index] is { } expected && expected != value.BonType) {
					throw Error("BON023", $"フィールド {field.Name} の型が前の要素から推定した型と異なります。", itemPos);
				}
				inferred[index] = value.BonType;
			}
			values.Add(value);
			SkipTrivia();
			if (AtEnd) {
				throw UnclosedError("レコード");
			}
			var c = Peek;
			if (c == ',') {
				ConsumeSymbol();
			} else if (c == '}') {
				ConsumeSymbol();
				return new BonRecord(schema, values);
			} else if (c is ']' or '>') {
				throw Error("BON004", $"'}}' の代わりに '{c}' があります。");
			} else {
				throw Error("BON005", "レコードの値の区切りに ',' が必要です。");
			}
		}
	}

	/// <summary>
	/// <c>[...]</c> を読む。現在位置は '['。
	/// </summary>
	/// <param name="schema">値の前（6.1）または親（6.3）で与えられたレコードのスキーマ</param>
	/// <param name="scalarField">親でスカラー配列と定義されていれば true</param>
	/// <param name="scalarType">親で指定された要素の型</param>
	/// <param name="topLevel">トップレベルの配列なら true</param>
	private IBonValue ParseArray(BonSchema? schema, bool scalarField, BonScalarType? scalarType, bool topLevel) {
		ConsumeSymbol();
		SkipTrivia();
		if (!AtEnd && Peek == '<') {
			if (schema is not null || scalarField) {
				throw Error("BON020", "配列のスキーマが重複しています。");
			}
			schema = ParseSchema();
		} else if (!AtEnd && Peek == '@') {
			if (topLevel) {
				throw Error("BON015", "トップレベルにスカラー配列は置けません。");
			}
			if (schema is not null || scalarType is not null) {
				throw Error("BON020", "配列のスキーマが重複しています。");
			}
			scalarType = ParseTypeAnnotation();
		}
		return schema is not null ? ParseRecordArrayBody(schema) : ParseScalarArrayBody(scalarType);
	}

	private BonRecordArray ParseRecordArrayBody(BonSchema schema) {
		var rows = new List<BonRecord>();
		var inferred = new BonType?[schema.Count];
		while (true) {
			SkipTrivia();
			if (AtEnd) {
				throw UnclosedError("配列");
			}
			switch (Peek) {
			case ']':
				ConsumeSymbol();
				return new BonRecordArray(schema, rows);
			case '{':
				rows.Add(ParseRecord(schema, inferred));
				break;
			default:
				throw ArrayElementError();
			}
		}
	}

	private BonScalarArray ParseScalarArrayBody(BonScalarType? declared) {
		var items = new List<IBonScalarValue?>();
		var inferred = declared;
		while (true) {
			SkipTrivia();
			if (AtEnd) {
				throw UnclosedError("配列");
			}
			switch (Peek) {
			case ']':
				ConsumeSymbol();
				return new BonScalarArray(declared, items);
			case '{':
				items.Add(ParseScalarElement(declared, ref inferred));
				break;
			default:
				throw ArrayElementError();
			}
		}
	}

	/// <summary>
	/// スカラー配列の要素 <c>{値}</c> を読む（仕様 5.2.2）。現在位置は '{'
	/// </summary>
	private IBonScalarValue? ParseScalarElement(BonScalarType? declared, ref BonScalarType? inferred) {
		ConsumeSymbol();
		SkipTrivia();
		IBonScalarValue? value = null;
		if (AtEnd) {
			throw UnclosedError("レコード");
		}
		switch (Peek) {
		case '}':
			break;
		case ',':
			throw Error("BON025", "スカラー配列の要素には値を1つだけ書けます。");
		case '{' or '[' or '<':
			throw Error("BON026", "スカラー配列の要素にレコードや配列は書けません。");
		case ']' or '>':
			throw Error("BON004", $"'}}' の代わりに '{Peek}' があります。");
		default: {
				var start = pos;
				value = ParseScalar(declared);
				var type = BonValueTypes.GetType(value);
				if (declared is { } d && d != type) {
					throw Error("BON022", $"型注釈 @{d.ToCode()} と値の型が一致しません。", start);
				}
				if (inferred is { } i && i != type) {
					throw Error("BON023", "要素の型が前の要素から推定した型と異なります。", start);
				}
				inferred = type;
				SkipTrivia();
				break;
			}
		}
		if (AtEnd) {
			throw UnclosedError("レコード");
		}
		switch (Peek) {
		case '}':
			ConsumeSymbol();
			return value;
		case ',':
			throw Error("BON025", "スカラー配列の要素には値を1つだけ書けます。");
		case ']' or '>':
			throw Error("BON004", $"'}}' の代わりに '{Peek}' があります。");
		default:
			throw Error("BON005", "スカラー配列の要素は '}' で閉じる必要があります。");
		}
	}

	private BonFormatException ArrayElementError() {
		return Peek switch {
			'<' or '@' => Error("BON021", "スキーマは配列の '[' の直後にだけ書けます。"),
			'}' or '>' => Error("BON004", $"']' の代わりに '{Peek}' があります。"),
			',' => Error("BON005", "配列の要素の間に ',' は書けません。"),
			_ => Error("BON005", "配列の要素は { } で書く必要があります。"),
		};
	}

	#endregion

	#region リテラル

	/// <summary>
	/// スカラーのリテラルを読む
	/// </summary>
	/// <param name="expected">型注釈で指定された型。<see cref="BonScalarType.UInt"/> なら整数を符号なし整数として読む（仕様 4.1）</param>
	private IBonScalarValue ParseScalar(BonScalarType? expected) {
		var c = Peek;
		IBonScalarValue value;
		if (c == '"') {
			value = ParseString();
		} else if (char.IsAsciiDigit(c) || c is '-' or '+' or '.') {
			value = ParseNumber(expected == BonScalarType.UInt);
		} else if (c is '@' or '#') {
			throw Error("BON005", $"予期しない '{c}' があります。");
		} else {
			value = ParseWord();
		}
		afterSymbol = false;
		return value;
	}

	private BonString ParseString() {
		var start = pos;
		pos++;
		var sb = new StringBuilder();
		while (true) {
			var quote = text.IndexOf('"', pos);
			if (quote < 0) {
				throw Error("BON003", "文字列が閉じられていません。", start);
			}
			sb.Append(text, pos, quote - pos);
			pos = quote + 1;
			if (pos < text.Length && text[pos] == '"') {
				sb.Append('"');
				pos++;
			} else {
				return new BonString(sb.ToString());
			}
		}
	}

	private IBonScalarValue ParseNumber(bool unsigned) {
		var start = pos;
		ScanToken();
		var token = text.AsSpan(start, pos - start);
		if (token is "-" && !AtEnd && IsTriviaStart(pos)) {
			throw Error("BON002", "'-' と数字の間に空白やコメントは置けません。");
		}
		var i = 0;
		var negative = token[0] == '-';
		if (negative) {
			i++;
		}
		var intStart = i;
		while (i < token.Length && char.IsAsciiDigit(token[i])) {
			i++;
		}
		var intPart = token[intStart..i];
		if (i == token.Length) {
			if (intPart.IsEmpty) {
				throw Error("BON008", $"数値の表記が正しくありません: \"{token}\"", start);
			}
			if (negative && !intPart.ContainsAnyExcept('0')) {
				throw Error("BON011", "整数の -0 は書けません。", start);
			}
			if (unsigned) {
				if (negative || !ulong.TryParse(intPart, NumberStyles.None, CultureInfo.InvariantCulture, out var natural)) {
					throw Error("BON009", $"整数が64ビット符号なし整数の範囲を超えています: \"{token}\"", start);
				}
				return new BonULong(natural);
			}
			if (!long.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer)) {
				throw Error("BON009", $"整数が64ビット符号付き整数の範囲を超えています: \"{token}\"", start);
			}
			return new BonLong(integer);
		}
		if (token[i] != '.') {
			throw Error("BON008", $"数値の表記が正しくありません: \"{token}\"", start);
		}
		i++;
		var fracStart = i;
		while (i < token.Length && char.IsAsciiDigit(token[i])) {
			i++;
		}
		var fracPart = token[fracStart..i];
		if (i != token.Length || (intPart.IsEmpty && fracPart.IsEmpty)) {
			throw Error("BON008", $"数値の表記が正しくありません: \"{token}\"", start);
		}
		var normalized = string.Concat(
			negative ? "-" : "",
			intPart.IsEmpty ? "0".AsSpan() : intPart,
			".",
			fracPart.IsEmpty ? "0".AsSpan() : fracPart);
		var number = double.Parse(normalized, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
		if (double.IsInfinity(number)) {
			throw Error("BON010", $"小数の絶対値が大きすぎます: \"{token}\"", start);
		}
		return new BonDouble(number);
	}

	private BonBool ParseWord() {
		var start = pos;
		ScanToken();
		var word = text.AsSpan(start, pos - start);
		switch (word) {
		case "true" or "t" or "真":
			return new BonBool(true);
		case "false" or "f" or "偽":
			return new BonBool(false);
		}
		if (word.Equals("true", StringComparison.OrdinalIgnoreCase) || word.Equals("false", StringComparison.OrdinalIgnoreCase)
			|| word is "T" or "F") {
			throw Error("BON012", $"論理値は小文字で書く必要があります: \"{word}\"", start);
		}
		throw Error("BON005", word.IsEmpty ? $"予期しない '{Peek}' があります。" : $"値として解釈できません: \"{word}\"", start);
	}

	#endregion

	#region 字句

	/// <summary>
	/// U+0000 と、UTF-8 で表せない対になっていないサロゲートを検出する（仕様 1章、3.1）
	/// </summary>
	private void CheckCharacters() {
		for (var i = 0; i < text.Length; i++) {
			var c = text[i];
			if (c == '\0') {
				throw Error("BON001", "U+0000 は使用できません。", i);
			}
			if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1])) {
				i++;
			} else if (char.IsSurrogate(c)) {
				throw Error("BON001", "対になっていないサロゲートがあります。", i);
			}
		}
	}

	/// <summary>
	/// 空白文字とコメントを読み飛ばす。
	/// 記号に隣接しない位置で読み飛ばした場合は BON002 とする（仕様 3.1）
	/// </summary>
	private void SkipTrivia() {
		var start = pos;
		SkipTriviaUnchecked();
		if (pos > start && !afterSymbol && !AtEnd && !IsSymbol(Peek)) {
			throw Error("BON002", "空白やコメントを置けない位置です。", start);
		}
	}

	private void SkipTriviaUnchecked() {
		while (!AtEnd) {
			var c = Peek;
			if (c <= ' ') {
				pos++;
			} else if (c == '#' && pos + 1 < text.Length && text[pos + 1] == '{') {
				var end = text.IndexOf("}#", pos + 2, StringComparison.Ordinal);
				if (end < 0) {
					throw Error("BON003", "コメントが閉じられていません。");
				}
				pos = end + 2;
			} else {
				break;
			}
		}
	}

	/// <summary>
	/// 名前・数値・論理値になりうる文字の並びを読み進める
	/// </summary>
	private void ScanToken() {
		while (!AtEnd && !IsDelimiter(pos)) {
			pos++;
		}
	}

	private bool IsDelimiter(int index) {
		var c = text[index];
		return IsSymbol(c) || c is '"' or '@' || IsTriviaStart(index);
	}

	private bool IsTriviaStart(int index) {
		var c = text[index];
		return c <= ' ' || (c == '#' && index + 1 < text.Length && text[index + 1] == '{');
	}

	/// <summary>
	/// 前後に空白・コメントを置ける記号（仕様 3.1）
	/// </summary>
	private static bool IsSymbol(char c) {
		return c is '<' or '>' or '{' or '}' or '[' or ']' or ',';
	}

	private void ConsumeSymbol() {
		pos++;
		afterSymbol = true;
	}

	private void ExpectSymbol(char symbol, string construct) {
		if (AtEnd) {
			throw UnclosedError(construct);
		}
		if (Peek != symbol) {
			throw Peek is '>' or ']' or '}'
				? Error("BON004", $"'{symbol}' の代わりに '{Peek}' があります。")
				: Error("BON005", $"'{symbol}' が必要です。");
		}
		ConsumeSymbol();
	}

	#endregion

	#region エラー

	private BonFormatException TypeMismatch(BonField field, int position) {
		return Error("BON022", $"フィールド {field.Name} の定義（{field}）と値の型が一致しません。", position);
	}

	private BonFormatException UnclosedError(string construct) {
		return Error("BON004", $"{construct}が閉じられていません。");
	}

	private BonFormatException Error(string code, string message) {
		return CreateError(code, message, text, pos);
	}

	private BonFormatException Error(string code, string message, int position) {
		return CreateError(code, message, text, position);
	}

	internal static BonFormatException CreateError(string code, string message, string text, int position) {
		position = Math.Clamp(position, 0, text.Length);
		var line = 1;
		var lineStart = 0;
		for (var i = 0; i < position; i++) {
			if (text[i] == '\n') {
				line++;
				lineStart = i + 1;
			}
		}
		return new BonFormatException(code, message, position, line, position - lineStart + 1);
	}

	#endregion
}
