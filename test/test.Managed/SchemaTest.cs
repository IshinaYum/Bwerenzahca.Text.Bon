using System;
using System.Collections.Generic;
using System.Text;
using Bwerenzahca.Text.Bon;
using Xunit;

namespace test.Managed;

public class SchemaTest {

	/// <summary>
	/// 002.bon のトップレベルのスキーマ
	/// </summary>
	private static BonSchema Schema002() {
		return new BonSchema(
			BonField.Scalar("orderId", BonScalarType.Int),
			BonField.Scalar("orderDate", BonScalarType.String),
			BonField.Record("customer", new BonSchema(
				BonField.Scalar("id", BonScalarType.Int),
				BonField.Scalar("name", BonScalarType.String),
				BonField.Scalar("tel", BonScalarType.String),
				BonField.Scalar("zip", BonScalarType.String),
				BonField.Scalar("addr", BonScalarType.String))),
			BonField.RecordArray("details", new BonSchema(
				BonField.Scalar("seq", BonScalarType.Int),
				BonField.Scalar("itemCode", BonScalarType.String),
				BonField.Scalar("quantity", BonScalarType.Int),
				BonField.Scalar("price", BonScalarType.Int))));
	}

	/// <summary>
	/// 003.bon のトップレベルのスキーマ
	/// </summary>
	private static BonSchema Schema003() {
		return new BonSchema(
			BonField.ScalarArray("a", BonScalarType.Int),
			BonField.ScalarArray("b"),
			BonField.Untyped("c"),
			BonField.Untyped("d"),
			BonField.Untyped("null"),
			BonField.RecordArray("emptyIsOk", new BonSchema(
				BonField.Scalar("foo", BonScalarType.String),
				BonField.Scalar("bar", BonScalarType.String))));
	}


	// ---- 基準例 ----

	[Fact]
	public void Schema001ToString() {
		var schema = new BonSchema(
			BonField.Untyped("orderId"),
			BonField.Untyped("orderDate"),
			BonField.Untyped("customer"),
			BonField.Untyped("details"));
		Assert.Equal("<orderId, orderDate, customer, details>", schema.ToString());
	}

	[Fact]
	public void Schema002ToString() {
		Assert.Equal(
			"<orderId@I, orderDate@S, customer<id@I, name@S, tel@S, zip@S, addr@S>, details[seq@I, itemCode@S, quantity@I, price@I]>",
			Schema002().ToString());
	}

	[Fact]
	public void Schema003ToString() {
		Assert.Equal(
			"<a[@I], b[], c, d, null, emptyIsOk[foo@S, bar@S]>",
			Schema003().ToString());
	}

	[Fact]
	public void Schema002Structure() {
		var schema = Schema002();
		Assert.Equal(4, schema.Count);
		Assert.Equal(["orderId", "orderDate", "customer", "details"], schema.Select(f => f.Name));

		var customer = schema["customer"];
		Assert.Equal(BonFieldKind.Record, customer.Kind);
		Assert.Null(customer.Type);
		Assert.NotNull(customer.Schema);
		Assert.Equal(5, customer.Schema.Count);
		Assert.Equal(BonScalarType.String, customer.Schema["addr"].Type);

		var details = schema[3];
		Assert.Equal("details", details.Name);
		Assert.Equal(BonFieldKind.RecordArray, details.Kind);
		Assert.Null(details.Type);
		Assert.Equal(3, details.Schema!.IndexOf("price"));
	}


	// ---- フィールド定義の種類 ----

	[Fact]
	public void UntypedField() {
		var f = BonField.Untyped("c");
		Assert.Equal("c", f.Name);
		Assert.Equal(BonFieldKind.Untyped, f.Kind);
		Assert.Null(f.Type);
		Assert.Null(f.Schema);
		Assert.Equal("c", f.ToString());
	}

	[Theory]
	[InlineData(BonScalarType.Bool, "x@B")]
	[InlineData(BonScalarType.Int, "x@I")]
	[InlineData(BonScalarType.Float, "x@F")]
	[InlineData(BonScalarType.String, "x@S")]
	public void ScalarField(BonScalarType type, string expected) {
		var f = BonField.Scalar("x", type);
		Assert.Equal(BonFieldKind.Scalar, f.Kind);
		Assert.Equal(type, f.Type);
		Assert.Null(f.Schema);
		Assert.Equal(expected, f.ToString());
	}

	[Fact]
	public void ScalarArrayFieldWithType() {
		var f = BonField.ScalarArray("a", BonScalarType.Float);
		Assert.Equal(BonFieldKind.ScalarArray, f.Kind);
		Assert.Equal(BonScalarType.Float, f.Type);
		Assert.Null(f.Schema);
		Assert.Equal("a[@F]", f.ToString());
	}

	[Fact]
	public void ScalarArrayFieldWithoutType() {
		// name[] は空のスキーマではなく、型注釈のないスカラー配列（4.2）
		var f = BonField.ScalarArray("b");
		Assert.Equal(BonFieldKind.ScalarArray, f.Kind);
		Assert.Null(f.Type);
		Assert.Null(f.Schema);
		Assert.Equal("b[]", f.ToString());
	}

	[Fact]
	public void RecordFieldNesting() {
		var inner = new BonSchema(BonField.Untyped("y"));
		var middle = new BonSchema(BonField.Record("x", inner));
		var outer = new BonSchema(BonField.RecordArray("w", middle), BonField.ScalarArray("v"));
		Assert.Equal("<w[x<y>], v[]>", outer.ToString());
		Assert.Same(inner, outer["w"].Schema!["x"].Schema);
	}

	[Fact]
	public void UndefinedTypeIsRejected() {
		Assert.Throws<ArgumentOutOfRangeException>(() => BonField.Scalar("x", (BonScalarType)99));
		Assert.Throws<ArgumentOutOfRangeException>(() => BonField.ScalarArray("x", (BonScalarType)99));
	}

	[Fact]
	public void NullNestedSchemaIsRejected() {
		Assert.Throws<ArgumentNullException>(() => BonField.Record("x", null!));
		Assert.Throws<ArgumentNullException>(() => BonField.RecordArray("x", null!));
	}


	// ---- 型コード ----

	[Theory]
	[InlineData('B', BonScalarType.Bool)]
	[InlineData('I', BonScalarType.Int)]
	[InlineData('U', BonScalarType.UInt)]
	[InlineData('F', BonScalarType.Float)]
	[InlineData('S', BonScalarType.String)]
	public void TypeCodeRoundTrip(char code, BonScalarType type) {
		Assert.True(BonTypeCode.TryParse(code, out var parsed));
		Assert.Equal(type, parsed);
		Assert.Equal(code, type.ToCode());
	}

	[Theory]
	[InlineData('b')]
	[InlineData('i')]
	[InlineData('u')]
	[InlineData('f')]
	[InlineData('s')]
	[InlineData('N')]
	[InlineData('@')]
	[InlineData(' ')]
	[InlineData('\0')]
	public void InvalidTypeCode(char code) {
		Assert.False(BonTypeCode.TryParse(code, out _));
	}


	// ---- フィールド名 ----

	[Theory]
	[InlineData("orderId")]
	[InlineData("a")]
	[InlineData("123")]           // 数字で始まってもよい
	[InlineData("-a")]            // - で始まってもよい
	[InlineData("_")]
	[InlineData("A-Z_a-z_0-9")]
	[InlineData("null")]          // キーワードではない
	[InlineData("t")]             // 論理値の表記と同じでもよい
	[InlineData("顧客名")]
	[InlineData("真")]
	[InlineData("ａｂｃ")]        // 全角英字（U+FF41〜）
	[InlineData("Ā")]        // U+0100 は使える最小の非 ASCII 文字
	public void ValidName(string name) {
		Assert.True(BonField.IsValidName(name));
		Assert.Equal(name, BonField.Untyped(name).Name);
	}

	[Theory]
	[InlineData("")]
	[InlineData("a b")]
	[InlineData(" a")]
	[InlineData("a\t")]
	[InlineData("a@I")]
	[InlineData("a,b")]
	[InlineData("a<b>")]
	[InlineData("a[]")]
	[InlineData("a{")]
	[InlineData("\"a\"")]
	[InlineData("a.b")]
	[InlineData("a#")]
	[InlineData("a+b")]
	[InlineData("a\0")]           // U+0000
	[InlineData("a\u007F")]       // DEL
	[InlineData("café")]     // U+0080〜U+00FF は使えない
	[InlineData("ÿ")]
	public void InvalidName(string name) {
		Assert.False(BonField.IsValidName(name));
		Assert.Throws<ArgumentException>(() => BonField.Untyped(name));
		Assert.Throws<ArgumentException>(() => BonField.Scalar(name, BonScalarType.Int));
		Assert.Throws<ArgumentException>(() => BonField.ScalarArray(name));
		Assert.Throws<ArgumentException>(() => BonField.Record(name, new BonSchema(BonField.Untyped("x"))));
		Assert.Throws<ArgumentException>(() => BonField.RecordArray(name, new BonSchema(BonField.Untyped("x"))));
	}

	[Fact]
	public void NullName() {
		Assert.False(BonField.IsValidName(null));
		Assert.Throws<ArgumentNullException>(() => BonField.Untyped(null!));
	}


	// ---- スキーマの制約 ----

	[Fact]
	public void EmptySchemaIsRejected() {
		// <> や name<> は空のスキーマとしてエラー（4.2）
		Assert.Throws<ArgumentException>(() => new BonSchema());
		Assert.Throws<ArgumentException>(() => new BonSchema(new List<BonField>()));
	}

	[Fact]
	public void DuplicateNameIsRejected() {
		Assert.Throws<ArgumentException>(() => new BonSchema(
			BonField.Untyped("orderId"),
			BonField.Untyped("orderDate"),
			BonField.Untyped("orderId")));
	}

	[Fact]
	public void DuplicateNameWithDifferentKindIsRejected() {
		Assert.Throws<ArgumentException>(() => new BonSchema(
			BonField.Scalar("a", BonScalarType.Int),
			BonField.ScalarArray("a")));
	}

	[Fact]
	public void NamesDifferingInCaseAreDistinct() {
		var schema = new BonSchema(BonField.Untyped("id"), BonField.Untyped("Id"));
		Assert.Equal(0, schema.IndexOf("id"));
		Assert.Equal(1, schema.IndexOf("Id"));
	}

	[Fact]
	public void SameNameInNestedSchemaIsAllowed() {
		// 重複の検査は同じスキーマの中だけ
		var schema = new BonSchema(
			BonField.Untyped("id"),
			BonField.Record("customer", new BonSchema(BonField.Untyped("id"))));
		Assert.Equal("<id, customer<id>>", schema.ToString());
	}

	[Fact]
	public void NullFieldIsRejected() {
		Assert.Throws<ArgumentException>(() => new BonSchema(BonField.Untyped("a"), null!));
		Assert.Throws<ArgumentNullException>(() => new BonSchema((IEnumerable<BonField>)null!));
	}

	[Fact]
	public void SchemaIsNotAffectedBySourceChanges() {
		var source = new List<BonField> { BonField.Untyped("a"), BonField.Untyped("b") };
		var schema = new BonSchema(source);
		source.Add(BonField.Untyped("c"));
		source[0] = BonField.Untyped("z");
		Assert.Equal("<a, b>", schema.ToString());

		var array = new[] { BonField.Untyped("a") };
		var schema2 = new BonSchema(array);
		array[0] = BonField.Untyped("z");
		Assert.Equal("<a>", schema2.ToString());
	}


	// ---- 検索 ----

	[Fact]
	public void LookupByName() {
		var schema = Schema003();
		Assert.Equal(4, schema.IndexOf("null"));
		Assert.True(schema.Contains("emptyIsOk"));
		Assert.True(schema.TryGetField("b", out var b));
		Assert.Equal(BonFieldKind.ScalarArray, b.Kind);

		Assert.Equal(-1, schema.IndexOf("foo"));   // 入れ子の中のフィールドは含まない
		Assert.False(schema.Contains("e"));
		Assert.False(schema.TryGetField("e", out var e));
		Assert.Null(e);
		Assert.Throws<KeyNotFoundException>(() => schema["e"]);
	}

	[Fact]
	public void LookupByIndex() {
		var schema = Schema003();
		Assert.Equal("a", schema[0].Name);
		Assert.Equal("emptyIsOk", schema[5].Name);
		Assert.Throws<IndexOutOfRangeException>(() => schema[6]);
		Assert.Throws<IndexOutOfRangeException>(() => schema[-1]);
	}


	// ---- 等価性（スキーマの重複判定などで内容を比べるため） ----

	[Fact]
	public void EqualSchemas() {
		var a = Schema002();
		var b = Schema002();
		Assert.NotSame(a, b);
		Assert.Equal(a, b);
		Assert.True(a.Equals((object)b));
		Assert.Equal(a.GetHashCode(), b.GetHashCode());
		Assert.Equal(Schema003(), Schema003());
	}

	[Fact]
	public void DifferentSchemas() {
		var baseSchema = new BonSchema(BonField.Scalar("a", BonScalarType.Int), BonField.Untyped("b"));

		// 順序が違う
		Assert.NotEqual(baseSchema, new BonSchema(BonField.Untyped("b"), BonField.Scalar("a", BonScalarType.Int)));
		// 型が違う
		Assert.NotEqual(baseSchema, new BonSchema(BonField.Scalar("a", BonScalarType.Float), BonField.Untyped("b")));
		// 型注釈の有無が違う
		Assert.NotEqual(baseSchema, new BonSchema(BonField.Untyped("a"), BonField.Untyped("b")));
		// フィールド数が違う
		Assert.NotEqual(baseSchema, new BonSchema(BonField.Scalar("a", BonScalarType.Int)));
		// 名前が違う（大文字小文字）
		Assert.NotEqual(baseSchema, new BonSchema(BonField.Scalar("a", BonScalarType.Int), BonField.Untyped("B")));
		Assert.False(baseSchema.Equals(null));
	}

	[Fact]
	public void DifferentFieldKinds() {
		var nested = new BonSchema(BonField.Untyped("x"));
		var fields = new[] {
			BonField.Untyped("f"),
			BonField.Scalar("f", BonScalarType.Int),
			BonField.ScalarArray("f", BonScalarType.Int),
			BonField.ScalarArray("f"),
			BonField.Record("f", nested),
			BonField.RecordArray("f", nested),
		};
		for (var i = 0; i < fields.Length; i++) {
			for (var j = 0; j < fields.Length; j++) {
				Assert.Equal(i == j, fields[i].Equals(fields[j]));
			}
		}
		Assert.NotEqual(
			BonField.Record("f", nested),
			BonField.Record("f", new BonSchema(BonField.Untyped("y"))));
	}
}
