using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;

namespace Bwerenzahca.Text.Bon;

/// <summary>
/// <see cref="ToBonAttribute"/> を付けたクラスに生成される、レコードとしての書き出し処理。
/// 入れ子のオブジェクトを書くために生成コード同士が使う。
/// </summary>
/// <remarks>
/// 静的メンバーなので、値の実行時の型ではなく宣言された型 <typeparamref name="TSelf"/> のスキーマと書き出し処理が使われる。
/// 派生クラスのインスタンスを渡しても、親のスキーマと食い違わない
/// </remarks>
/// <typeparam name="TSelf">実装する型自身</typeparam>
[EditorBrowsable(EditorBrowsableState.Never)]
public interface IBonRecordWriter<TSelf> where TSelf: IBonRecordWriter<TSelf> {

	/// <summary>この型のスキーマ</summary>
	static abstract BonSchema Schema { get; }

	/// <summary>スキーマなしで <c>{...}</c> を書く</summary>
	static abstract void WriteRecord(BonEmitter emitter, TSelf value);

	/// <summary><see cref="Schema"/> と等しい <paramref name="schema"/> を使ってレコードを作る</summary>
	static abstract BonRecord ToRecord(TSelf value, BonSchema schema);
}

/// <summary>
/// ソースジェネレーターが生成したコードから呼ぶ変換処理（specs/sourceGenerate.md）。直接使うことは想定していない。
/// </summary>
[EditorBrowsable(EditorBrowsableState.Never)]
public static class BonSerializationHelper {

	private const string DateFormat = "yyyy-MM-dd";
	private const string TimeFormat = "HH:mm:ss.fffffff";
	private const string ShortTimeFormat = "HH:mm:ss";
	private const string DateTimeFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffff";
	private const string DateTimeOffsetFormat = "yyyy-MM-dd'T'HH:mm:ss.fffffffzzz";

	#region 生成メソッドの本体

	public static void Serialize<T>(Stream outStream, T value, bool withSchema, BonWriterOptions? options) where T: IBonRecordWriter<T>
		=> BonEmitter.Write(outStream, options, emitter => WriteRoot(emitter, value, withSchema));

	public static string SerializeToString<T>(T value, bool withSchema, BonWriterOptions? options) where T: IBonRecordWriter<T>
		=> BonEmitter.WriteToString(options, emitter => WriteRoot(emitter, value, withSchema));

	private static void WriteRoot<T>(BonEmitter emitter, T value, bool withSchema) where T: IBonRecordWriter<T> {
		if (withSchema) {
			emitter.WriteSchema(T.Schema);
		}
		T.WriteRecord(emitter, value);
	}

	public static BonSchema SchemaOf<T>() where T: IBonRecordWriter<T> => T.Schema;

	/// <exception cref="ArgumentException"><paramref name="schema"/> が型のスキーマと等しくない</exception>
	public static BonRecord ToBon<T>(T value, BonSchema? schema) where T: IBonRecordWriter<T> {
		if (schema is not null && !schema.Equals(T.Schema)) {
			throw new ArgumentException($"{typeof(T)} のスキーマと一致しません。", nameof(schema));
		}
		return T.ToRecord(value, schema ?? T.Schema);
	}

	#endregion

	#region 文字列にする型の書式

	public static string? Format(DateOnly? value) => value?.ToString(DateFormat, CultureInfo.InvariantCulture);
	public static string? Format(TimeOnly? value) => value?.ToString(TimeFormat, CultureInfo.InvariantCulture);
	public static string? Format(DateTime? value) => value?.ToString(DateTimeFormat, CultureInfo.InvariantCulture);
	public static string? Format(DateTimeOffset? value) => value?.ToString(DateTimeOffsetFormat, CultureInfo.InvariantCulture);
	public static string? Format(Guid? value) => value?.ToString("D");

	/// <summary>enum を名前にする。<see cref="FlagsAttribute"/> 付きの組み合わせは <c>"A, B"</c> とする</summary>
	/// <exception cref="ArgumentException">名前のない値</exception>
	public static string? FormatEnum<TEnum>(TEnum? value) where TEnum: struct, Enum {
		if (value is not { } v) {
			return null;
		}
		var text = v.ToString();
		// 名前で表せない値は数値の表記になる。enum のメンバー名が数字や - で始まることはない
		return char.IsAsciiDigit(text[0]) || text[0] == '-'
			? throw new ArgumentException($"{typeof(TEnum).Name} に名前のない値は書き出せません: {text}", nameof(value))
			: text;
	}

	#endregion

	#region BonEmitter への書き出し

	public static void Write(BonEmitter emitter, bool? value) {
		if (value is { } v) emitter.WriteBool(v); else emitter.WriteNull();
	}

	public static void Write(BonEmitter emitter, long? value) {
		if (value is { } v) emitter.WriteInt(v); else emitter.WriteNull();
	}

	public static void Write(BonEmitter emitter, ulong? value) {
		if (value is { } v) emitter.WriteUInt(v); else emitter.WriteNull();
	}

	public static void Write(BonEmitter emitter, double? value) {
		if (value is { } v) emitter.WriteFloat(v); else emitter.WriteNull();
	}

	public static void Write(BonEmitter emitter, string? value) => emitter.WriteString(value);

	public static void WriteRecord<T>(BonEmitter emitter, T? value) where T: class, IBonRecordWriter<T> {
		if (value is null) {
			emitter.WriteNull();
		} else {
			T.WriteRecord(emitter, value);
		}
	}

	public static void WriteScalarArray<T>(BonEmitter emitter, IEnumerable<T>? items, Action<BonEmitter, T> writeItem) {
		if (items is null) {
			emitter.WriteNull();
			return;
		}
		emitter.BeginScalarArray();
		foreach (var item in items) {
			writeItem(emitter, item);
		}
		emitter.EndScalarArray();
	}

	/// <remarks>null のレコードを表す書き方がないため、null の要素は読み飛ばす</remarks>
	public static void WriteRecordArray<T>(BonEmitter emitter, IEnumerable<T?>? items) where T: class, IBonRecordWriter<T> {
		if (items is null) {
			emitter.WriteNull();
			return;
		}
		emitter.BeginRecordArray();
		foreach (var item in items) {
			if (item is not null) {
				T.WriteRecord(emitter, item);
			}
		}
		emitter.EndRecordArray();
	}

	public static void WriteDictionary<TKey, TValue>(
		BonEmitter emitter, IEnumerable<KeyValuePair<TKey, TValue>>? items,
		Action<BonEmitter, TKey> writeKey, Action<BonEmitter, TValue> writeValue) {
		if (items is null) {
			emitter.WriteNull();
			return;
		}
		emitter.BeginRecordArray();
		foreach (var (key, value) in items) {
			emitter.BeginRecord();
			writeKey(emitter, key);
			writeValue(emitter, value);
			emitter.EndRecord();
		}
		emitter.EndRecordArray();
	}

	#endregion

	#region BON の値の作成

	public static IBonScalarValue? ToValue(bool? value) => value is { } v ? new BonBool(v) : null;
	public static IBonScalarValue? ToValue(long? value) => value is { } v ? new BonLong(v) : null;
	public static IBonScalarValue? ToValue(ulong? value) => value is { } v ? new BonULong(v) : null;
	public static IBonScalarValue? ToValue(double? value) => value is { } v ? new BonDouble(v) : null;
	public static IBonScalarValue? ToValue(string? value) => value is null ? null : new BonString(value);

	public static IBonValue? ToRecord<T>(T? value, BonField field) where T: class, IBonRecordWriter<T>
		=> value is null ? null : T.ToRecord(value, field.Schema!);

	public static IBonValue? ToScalarArray<T>(IEnumerable<T>? items, BonField field, Func<T, IBonScalarValue?> toValue) {
		if (items is null) {
			return null;
		}
		var values = new List<IBonScalarValue?>();
		foreach (var item in items) {
			values.Add(toValue(item));
		}
		return new BonScalarArray(field.Type, values);
	}

	/// <remarks><see cref="WriteRecordArray"/> と同じく、null の要素は読み飛ばす</remarks>
	public static IBonValue? ToRecordArray<T>(IEnumerable<T?>? items, BonField field) where T: class, IBonRecordWriter<T> {
		if (items is null) {
			return null;
		}
		var records = new List<BonRecord>();
		foreach (var item in items) {
			if (item is not null) {
				records.Add(T.ToRecord(item, field.Schema!));
			}
		}
		return new BonRecordArray(field.Schema!, records);
	}

	public static IBonValue? ToDictionary<TKey, TValue>(
		IEnumerable<KeyValuePair<TKey, TValue>>? items, BonField field,
		Func<TKey, BonField, IBonValue?> toKey, Func<TValue, BonField, IBonValue?> toValue) {
		if (items is null) {
			return null;
		}
		var schema = field.Schema!;
		var records = new List<BonRecord>();
		foreach (var (key, value) in items) {
			records.Add(new BonRecord(schema, toKey(key, schema[0]), toValue(value, schema[1])));
		}
		return new BonRecordArray(schema, records);
	}

	#endregion

	#region 読み込み

	/// <exception cref="ArgumentNullException"><paramref name="value"/> が null</exception>
	/// <exception cref="InvalidCastException">レコードではない</exception>
	public static BonRecord AsRecord(IBonValue value) {
		ArgumentNullException.ThrowIfNull(value);
		return value as BonRecord ?? throw new InvalidCastException($"{value.BonType} をオブジェクトとして読み込めません。レコードが必要です。");
	}

	/// <summary>フィールドがレコードのスキーマにあれば値を取り出す。空欄なら <paramref name="value"/> は null</summary>
	public static bool TryGetField(BonRecord record, string name, out IBonValue? value) {
		var index = record.Schema.IndexOf(name);
		value = index >= 0 ? record[index] : null;
		return index >= 0;
	}

	/// <exception cref="ArgumentNullException"><paramref name="value"/> が null</exception>
	public static T Required<T>(T? value, string name) where T: struct
		=> value ?? throw NullNotAllowed(name);

	/// <exception cref="ArgumentNullException"><paramref name="value"/> が null</exception>
	public static T Required<T>([NotNull] T? value, string name) where T: class
		=> value ?? throw NullNotAllowed(name);

	private static ArgumentNullException NullNotAllowed(string name)
		=> new(name, $"null を許容しないメンバーに null は読み込めません: {name}");

	private static InvalidCastException Mismatch(IBonValue value, string name, string target)
		=> new($"フィールド {name} の値（{value.BonType}）を {target} に変換できません。");

	public static bool? ReadBool(IBonValue? value, string name) => value switch {
		null => null,
		BonBool v => v.Value,
		_ => throw Mismatch(value, name, "bool"),
	};

	private static long? ReadSigned(IBonValue? value, string name, string target) => value switch {
		null => null,
		BonInt v => v.Value,
		BonLong v => v.Value,
		_ => throw Mismatch(value, name, target),
	};

	private static ulong? ReadUnsigned(IBonValue? value, string name, string target) => value switch {
		null => null,
		BonULong v => v.Value,
		BonInt v => checked((ulong)v.Value),
		BonLong v => checked((ulong)v.Value),
		_ => throw Mismatch(value, name, target),
	};

	private static double? ReadFloat(IBonValue? value, string name, string target) => value switch {
		null => null,
		BonDouble v => v.Value,
		_ => throw Mismatch(value, name, target),
	};

	private static string? ReadText(IBonValue? value, string name, string target) => value switch {
		null => null,
		BonString v => v.Value,
		_ => throw Mismatch(value, name, target),
	};

	public static sbyte? ReadSByte(IBonValue? value, string name) => checked((sbyte?)ReadSigned(value, name, "sbyte"));
	public static short? ReadInt16(IBonValue? value, string name) => checked((short?)ReadSigned(value, name, "short"));
	public static int? ReadInt32(IBonValue? value, string name) => checked((int?)ReadSigned(value, name, "int"));
	public static long? ReadInt64(IBonValue? value, string name) => ReadSigned(value, name, "long");
	public static byte? ReadByte(IBonValue? value, string name) => checked((byte?)ReadUnsigned(value, name, "byte"));
	public static ushort? ReadUInt16(IBonValue? value, string name) => checked((ushort?)ReadUnsigned(value, name, "ushort"));
	public static uint? ReadUInt32(IBonValue? value, string name) => checked((uint?)ReadUnsigned(value, name, "uint"));
	public static ulong? ReadUInt64(IBonValue? value, string name) => ReadUnsigned(value, name, "ulong");
	public static double? ReadDouble(IBonValue? value, string name) => ReadFloat(value, name, "double");

	/// <exception cref="OverflowException">float の範囲を超える</exception>
	public static float? ReadSingle(IBonValue? value, string name) {
		if (ReadFloat(value, name, "float") is not { } v) {
			return null;
		}
		var result = (float)v;
		// double から float への変換は範囲外でも例外にならず無限大になる
		return float.IsInfinity(result) && double.IsFinite(v)
			? throw new OverflowException($"フィールド {name} の値が float の範囲を超えています。")
			: result;
	}

	public static decimal? ReadDecimal(IBonValue? value, string name) => value switch {
		null => null,
		BonInt v => v.Value,
		BonLong v => v.Value,
		BonDouble v => (decimal)v.Value,
		_ => throw Mismatch(value, name, "decimal"),
	};

	public static string? ReadString(IBonValue? value, string name) => ReadText(value, name, "string");

	public static DateOnly? ReadDateOnly(IBonValue? value, string name)
		=> ReadText(value, name, "DateOnly") is not { Length: > 0 } text ? null
			: DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var v) ? v
			: throw InvalidFormat(text, name, "DateOnly");

	public static TimeOnly? ReadTimeOnly(IBonValue? value, string name)
		=> ReadText(value, name, "TimeOnly") is not { Length: > 0 } text ? null
			: TimeOnly.TryParseExact(text, [ShortTimeFormat, TimeFormat], CultureInfo.InvariantCulture, DateTimeStyles.None, out var v) ? v
			: throw InvalidFormat(text, name, "TimeOnly");

	public static DateTime? ReadDateTime(IBonValue? value, string name)
		=> ReadText(value, name, "DateTime") is not { Length: > 0 } text ? null
			: DateTime.TryParseExact(text, [DateFormat, DateTimeFormat], CultureInfo.InvariantCulture, DateTimeStyles.None, out var v) ? v
			: throw InvalidFormat(text, name, "DateTime");

	/// <remarks>日付だけのときは、その日付でのローカルタイムゾーンのオフセットを使う</remarks>
	public static DateTimeOffset? ReadDateTimeOffset(IBonValue? value, string name)
		=> ReadText(value, name, "DateTimeOffset") is not { Length: > 0 } text ? null
			: DateTimeOffset.TryParseExact(text, [DateFormat, DateTimeOffsetFormat], CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var v) ? v
			: throw InvalidFormat(text, name, "DateTimeOffset");

	public static Guid? ReadGuid(IBonValue? value, string name)
		=> ReadText(value, name, "Guid") is not { Length: > 0 } text ? null
			: Guid.TryParseExact(text, "D", out var v) ? v
			: throw InvalidFormat(text, name, "Guid");

	/// <remarks>大文字・小文字を区別し、数値の表記は受け付けない</remarks>
	public static TEnum? ReadEnum<TEnum>(IBonValue? value, string name) where TEnum: struct, Enum {
		if (ReadText(value, name, typeof(TEnum).Name) is not { Length: > 0 } text) {
			return null;
		}
		string[] parts = typeof(TEnum).IsDefined(typeof(FlagsAttribute), inherit: false) ? text.Split(", ") : [text];
		var names = Enum.GetNames<TEnum>();
		return Array.TrueForAll(parts, part => Array.IndexOf(names, part) >= 0) && Enum.TryParse<TEnum>(text, out var v) ? v
			: throw InvalidFormat(text, name, typeof(TEnum).Name);
	}

	private static FormatException InvalidFormat(string text, string name, string target)
		=> new($"フィールド {name} の文字列を {target} に変換できません: \"{text}\"");

	public static T? ReadObject<T>(IBonValue? value, string name) where T: class, IFromBon<T> => value switch {
		null => null,
		BonRecord => T.FromBon(value),
		_ => throw Mismatch(value, name, typeof(T).Name),
	};

	public static List<T>? ReadList<T>(IBonValue? value, string name, Func<IBonValue?, string, T> readItem) {
		if (value is null) {
			return null;
		}
		// 要素のない配列は、スキーマによってどちらの配列にもなりうる
		IReadOnlyList<IBonValue?> items = value switch {
			BonScalarArray v => v,
			BonRecordArray v => v,
			_ => throw Mismatch(value, name, "配列"),
		};
		var list = new List<T>(items.Count);
		foreach (var item in items) {
			list.Add(readItem(item, name));
		}
		return list;
	}

	public static T[]? ReadArray<T>(IBonValue? value, string name, Func<IBonValue?, string, T> readItem)
		=> ReadList(value, name, readItem)?.ToArray();

	/// <exception cref="ArgumentException">キーが重複している</exception>
	public static TDictionary? ReadDictionary<TDictionary, TKey, TValue>(
		IBonValue? value, string name,
		Func<IBonValue?, string, TKey> readKey, Func<IBonValue?, string, TValue> readValue)
		where TDictionary: class, IDictionary<TKey, TValue>, new() {
		if (value is null) {
			return null;
		}
		var dictionary = new TDictionary();
		if (value is BonScalarArray { Count: 0 }) {
			return dictionary;
		}
		if (value is not BonRecordArray records) {
			throw Mismatch(value, name, "IDictionary");
		}
		foreach (var record in records) {
			TryGetField(record, "key", out var key);
			TryGetField(record, "value", out var item);
			dictionary.Add(readKey(key, name), readValue(item, name));
		}
		return dictionary;
	}

	#endregion
}
