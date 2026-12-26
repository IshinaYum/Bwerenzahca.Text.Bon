using System;
using System.Collections;
using System.Collections.Generic;

namespace Bwerenzahca.Text.Bon;

/// <summary>スキーマ順に値を保持するレコード。null は BON の空欄を表す。</summary>
public sealed class BonRecord: IBonValue, IReadOnlyList<IBonValue?> {
	private readonly IBonValue?[] values;

	public BonRecord(BonSchema schema, params IBonValue?[] values)
		: this(schema, (IEnumerable<IBonValue?>)values) {
	}

	public BonRecord(BonSchema schema, IEnumerable<IBonValue?> values) {
		ArgumentNullException.ThrowIfNull(schema);
		ArgumentNullException.ThrowIfNull(values);
		Schema = schema;
		var supplied = new List<IBonValue?>(values);
		if (supplied.Count > schema.Count) {
			throw new ArgumentException("値の数がスキーマのフィールド数を超えています。", nameof(values));
		}
		this.values = new IBonValue?[schema.Count];
		for (var i = 0; i < supplied.Count; i++) {
			BonValueTypes.ValidateField(schema[i], supplied[i], nameof(values));
			this.values[i] = supplied[i];
		}
	}

	public BonType BonType { get => BonType.Record; }

	public BonSchema Schema { get; }
	public int Count => values.Length;
	public IBonValue? this[int index] => values[index];
	public IBonValue? this[string name] {
		get {
			var index = Schema.IndexOf(name);
			return index >= 0 ? values[index] : throw new KeyNotFoundException($"フィールドがありません: \"{name}\"");
		}
	}
	public IEnumerator<IBonValue?> GetEnumerator() => ((IEnumerable<IBonValue?>)values).GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>同じスキーマに従うレコードの配列。</summary>
public sealed class BonRecordArray: IBonValue, IReadOnlyList<BonRecord> {
	private readonly BonRecord[] items;

	public BonRecordArray(BonSchema schema, params BonRecord[] items)
		: this(schema, (IEnumerable<BonRecord>)items) {
	}

	public BonRecordArray(BonSchema schema, IEnumerable<BonRecord> items) {
		ArgumentNullException.ThrowIfNull(schema);
		ArgumentNullException.ThrowIfNull(items);
		Schema = schema;
		this.items = [.. items];
		var inferred = new BonType?[schema.Count];
		for (var row = 0; row < this.items.Length; row++) {
			var item = this.items[row];
			if (item is null || !item.Schema.Equals(schema)) {
				throw new ArgumentException($"{row} 番目のレコードのスキーマが一致しません。", nameof(items));
			}
			for (var column = 0; column < schema.Count; column++) {
				if (schema[column].Kind != BonFieldKind.Untyped || item[column] is null) continue;
				var type = item[column]!.BonType;
				if (inferred[column] is { } previous && previous != type) {
					throw new ArgumentException($"{row} 番目のレコードの {schema[column].Name} の型が一致しません。", nameof(items));
				}
				inferred[column] = type;
			}
		}
	}

	public BonType BonType { get => BonType.RecordArray; }

	public BonSchema Schema { get; }
	public int Count => items.Length;
	public BonRecord this[int index] => items[index];
	public IEnumerator<BonRecord> GetEnumerator() => ((IEnumerable<BonRecord>)items).GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

/// <summary>スカラー値の配列。null は空の要素を表す。</summary>
public sealed class BonScalarArray: IBonValue, IReadOnlyList<IBonScalarValue?> {
	private readonly IBonScalarValue?[] items;

	public BonScalarArray(BonScalarType? elementType, params IBonScalarValue?[] items)
		: this(elementType, (IEnumerable<IBonScalarValue?>)items) {
	}

	public BonScalarArray(BonScalarType? elementType, IEnumerable<IBonScalarValue?> items) {
		ArgumentNullException.ThrowIfNull(items);
		if (elementType is { } declared && !Enum.IsDefined(declared)) {
			throw new ArgumentOutOfRangeException(nameof(elementType));
		}
		this.items = [.. items];
		var inferred = elementType;
		for (var i = 0; i < this.items.Length; i++) {
			if (this.items[i] is null) continue;
			var actual = BonValueTypes.GetType(this.items[i]!);
			if (inferred is { } expected && expected != actual) {
				throw new ArgumentException($"{i} 番目の要素の型が一致しません。", nameof(items));
			}
			if (actual == BonScalarType.UInt && elementType is null) {
				// 符号なし整数は型注釈 @U の位置にだけ書ける（仕様 4.3）
				throw new ArgumentException($"{i} 番目の要素は符号なし整数です。要素の型に UInt を指定してください。", nameof(items));
			}
			inferred = actual;
		}
		ElementType = elementType;
		InferredType = inferred;
	}

	public BonType BonType { get => BonType.ScalarArray; }

	/// <summary>明示された要素型。型注釈がなければ null。</summary>
	public BonScalarType? ElementType { get; }
	/// <summary>型注釈または値から決まった要素型。全要素が null なら null。</summary>
	public BonScalarType? InferredType { get; }
	public int Count => items.Length;
	public IBonScalarValue? this[int index] => items[index];
	public IEnumerator<IBonScalarValue?> GetEnumerator() => ((IEnumerable<IBonScalarValue?>)items).GetEnumerator();
	IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
}

internal static class BonValueTypes {

	internal static BonScalarType GetType(IBonValue value) => value.BonType switch {
		BonType.Bool => BonScalarType.Bool,
		BonType.Int => BonScalarType.Int,
		BonType.UInt => BonScalarType.UInt,
		BonType.Float => BonScalarType.Float,
		BonType.String => BonScalarType.String,
		_ => throw new ArgumentException("未対応の値型です。", nameof(value)),
	};

	internal static void ValidateField(BonField field, IBonValue? value, string argumentName) {
		if (value is null) return;
		var valid = field.Kind switch {
			// 符号なし整数は型注釈 @U の位置にだけ書ける（仕様 4.3）
			BonFieldKind.Untyped => (value is IBonScalarValue && value.BonType != BonType.UInt) || value is BonRecord || value is BonRecordArray || value is BonScalarArray,
			BonFieldKind.Scalar => value is IBonScalarValue && GetType(value) == field.Type,
			BonFieldKind.Record => value is BonRecord record && record.Schema.Equals(field.Schema),
			BonFieldKind.RecordArray => value is BonRecordArray records && records.Schema.Equals(field.Schema),
			BonFieldKind.ScalarArray => value is BonScalarArray scalars
				&& (field.Type is null || scalars.ElementType is null || scalars.ElementType == field.Type)
				&& (field.Type is null || scalars.InferredType is null || scalars.InferredType == field.Type),
			_ => false,
		};
		if (!valid) throw new ArgumentException($"フィールド {field.Name} の値が定義と一致しません。", argumentName);
	}
}
