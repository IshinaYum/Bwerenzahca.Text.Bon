using System.Text;
using Bwerenzahca.Text.Bon;

namespace test.Managed;

public class ParserTest {

	private static string ExamplePath(string name) {
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null) {
			var candidate = Path.Combine(dir.FullName, "examples", "data", name);
			if (File.Exists(candidate)) {
				return candidate;
			}
			dir = dir.Parent;
		}
		throw new FileNotFoundException(name);
	}

	private static BonFormatException Fail(string text) {
		return Assert.Throws<BonFormatException>(() => BonParser.Parse(text));
	}

	private static long Long(IBonValue? value) => Assert.IsType<BonLong>(value).Value;
	private static ulong ULong(IBonValue? value) => Assert.IsType<BonULong>(value).Value;
	private static double Double(IBonValue? value) => Assert.IsType<BonDouble>(value).Value;
	private static string Str(IBonValue? value) => Assert.IsType<BonString>(value).Value;
	private static bool Bool(IBonValue? value) => Assert.IsType<BonBool>(value).Value;

	#region 基準例

	[Fact]
	public void Example001ReadsValueSideSchemas() {
		var orders = Assert.IsType<BonRecordArray>(BonParser.ParseFile(ExamplePath("001.bon")));
		Assert.Equal("<orderId, orderDate, customer, details>", orders.Schema.ToString());
		Assert.Equal(2, orders.Count);
		var first = orders[0];
		Assert.Equal(100145, Long(first["orderId"]));
		Assert.Equal("2026-12-02", Str(first["orderDate"]));
		var customer = Assert.IsType<BonRecord>(first["customer"]);
		Assert.Equal("<id, name, tel, zip, addr>", customer.Schema.ToString());
		Assert.Equal("Bob Smith", Str(customer["name"]));
		Assert.Equal("札幌市北区北６条西１丁目１－１", Str(customer["addr"]));
		var details = Assert.IsType<BonRecordArray>(first["details"]);
		Assert.Equal(3, details.Count);
		Assert.Equal(3980, Long(details[2]["price"]));
		Assert.Equal(4, Assert.IsType<BonRecordArray>(orders[1]["details"]).Count);
	}

	[Fact]
	public void Example002ReadsParentNestedSchemasAndMatches001() {
		var typed = Assert.IsType<BonRecordArray>(BonParser.ParseFile(ExamplePath("002.bon")));
		var untyped = Assert.IsType<BonRecordArray>(BonParser.ParseFile(ExamplePath("001.bon")));
		Assert.Equal(BonFieldKind.Record, typed.Schema["customer"].Kind);
		Assert.Equal(BonFieldKind.RecordArray, typed.Schema["details"].Kind);
		Assert.Equal(untyped.Count, typed.Count);
		for (var row = 0; row < typed.Count; row++) {
			Assert.Equal(Long(untyped[row]["orderId"]), Long(typed[row]["orderId"]));
			var c1 = Assert.IsType<BonRecord>(untyped[row]["customer"]);
			var c2 = Assert.IsType<BonRecord>(typed[row]["customer"]);
			for (var i = 0; i < c1.Count; i++) {
				if (c1.Schema[i].Name == "name" && row == 0) {
					Assert.Equal("Alice Johnson", Str(c2[i]));
					continue;
				}
				Assert.Equal(((IBonScalarValue)c1[i]!).ToStr(), ((IBonScalarValue)c2[i]!).ToStr());
			}
			var d1 = Assert.IsType<BonRecordArray>(untyped[row]["details"]);
			var d2 = Assert.IsType<BonRecordArray>(typed[row]["details"]);
			Assert.Equal(d1.Count, d2.Count);
			for (var i = 0; i < d1.Count; i++) {
				Assert.Equal(Str(d1[i]["itemCode"]), Str(d2[i]["itemCode"]));
				Assert.Equal(Long(d1[i]["quantity"]), Long(d2[i]["quantity"]));
			}
		}
	}

	[Fact]
	public void Example003ReadsScalarArraysAndEmptyArray() {
		var record = Assert.IsType<BonRecord>(BonParser.ParseFile(ExamplePath("003.bon")));
		var a = Assert.IsType<BonScalarArray>(record["a"]);
		Assert.Equal(BonScalarType.Int, a.ElementType);
		Assert.Equal(new long[] { 2, 3, 5, 7, 11, 13, 17, 19, 23 }, a.Select(v => v!.ToLong()));
		var b = Assert.IsType<BonScalarArray>(record["b"]);
		Assert.Equal(BonScalarType.String, b.ElementType);
		Assert.Equal(new[] { "fooooo", "baaaaa" }, b.Select(v => v!.ToStr()));
		var c = Assert.IsType<BonScalarArray>(record["c"]);
		Assert.Equal(BonScalarType.Int, c.ElementType);
		Assert.Equal(4, c.Count);
		var d = Assert.IsType<BonScalarArray>(record["d"]);
		Assert.Null(d.ElementType);
		Assert.Equal(BonScalarType.Float, d.InferredType);
		Assert.Equal(new[] { -1.0, -2.0 }, d.Select(v => v!.ToDouble()));
		var nulls = Assert.IsType<BonScalarArray>(record["null"]);
		Assert.Equal(3, nulls.Count);
		Assert.All(nulls, Assert.Null);
		Assert.Null(nulls.InferredType);
		var empty = Assert.IsType<BonRecordArray>(record["emptyIsOk"]);
		Assert.Empty(empty);
		Assert.Equal("<foo@S, bar@S>", empty.Schema.ToString());
	}

	#endregion

	#region 入力経路

	private const string Small = "<a@I, b>{1, \"x\"}";

	[Fact]
	public void StreamTextReaderAndBytesGiveSameResult() {
		var bytes = Encoding.UTF8.GetBytes(Small);
		using var stream = new MemoryStream(bytes);
		using var reader = new StringReader(Small);
		foreach (var value in new[] { BonParser.Parse(stream), BonParser.Parse(reader), BonParser.Parse(bytes.AsSpan()) }) {
			var record = Assert.IsType<BonRecord>(value);
			Assert.Equal(1, Long(record["a"]));
			Assert.Equal("x", Str(record["b"]));
		}
		Assert.Equal(bytes.Length, stream.Position);
	}

	[Fact]
	public void ByteOrderMarkIsSkipped() {
		var bytes = new byte[] { 0xEF, 0xBB, 0xBF }.Concat(Encoding.UTF8.GetBytes(Small)).ToArray();
		Assert.IsType<BonRecord>(BonParser.Parse(new MemoryStream(bytes)));
	}

	[Fact]
	public void InvalidUtf8IsBon001WithPosition() {
		var bytes = Encoding.UTF8.GetBytes("<a>\n{\"").Concat(new byte[] { 0xFF }).Concat(Encoding.UTF8.GetBytes("\"}")).ToArray();
		var e = Assert.Throws<BonFormatException>(() => BonParser.Parse(new MemoryStream(bytes)));
		Assert.Equal("BON001", e.Code);
		Assert.Equal(2, e.Line);
		Assert.Equal(3, e.Column);
	}

	[Fact]
	public void ParseFileReadsUtf8File() {
		var path = Path.GetTempFileName();
		try {
			File.WriteAllText(path, "<名前>{\"値\"}", new UTF8Encoding(false));
			Assert.Equal("値", Str(Assert.IsType<BonRecord>(BonParser.ParseFile(path))["名前"]));
		} finally {
			File.Delete(path);
		}
	}

	[Fact]
	public void ErrorReportsLineAndColumn() {
		var e = Fail("<a, b>\r\n{1,\r\n  +5}");
		Assert.Equal("BON008", e.Code);
		Assert.Equal(3, e.Line);
		Assert.Equal(3, e.Column);
	}

	#endregion

	#region 値・空欄

	[Theory]
	[InlineData("{1, 2, 3}", "1", "2", "3")]
	[InlineData("{1, , 3}", "1", null, "3")]
	[InlineData("{, 2, 3}", null, "2", "3")]
	[InlineData("{1, 2, }", "1", "2", null)]
	[InlineData("{1, , }", "1", null, null)]
	[InlineData("{1}", "1", null, null)]
	[InlineData("{}", null, null, null)]
	[InlineData("{ , \t, }", null, null, null)]
	public void BlankItemsAreNull(string record, string? a, string? b, string? c) {
		var value = Assert.IsType<BonRecord>(BonParser.Parse("<a, b, c>" + record));
		Assert.Equal(3, value.Count);
		Assert.Equal(new[] { a, b, c }, value.Select(v => ((IBonScalarValue?)v)?.ToStr()));
	}

	[Fact]
	public void EmptyStringIsNotNull() {
		var value = Assert.IsType<BonRecord>(BonParser.Parse("<a, b, c>{1, \"\"}"));
		Assert.Equal("", Str(value["b"]));
		Assert.Null(value["c"]);
	}

	[Theory]
	[InlineData("\"say \"\"hello\"\"\"", "say \"hello\"")]
	[InlineData("\"\"\"\"", "\"")]
	[InlineData("\"\"", "")]
	[InlineData("\"a\\nb #{x}# , }\"", "a\\nb #{x}# , }")]
	[InlineData("\"行1\r\n行2\"", "行1\r\n行2")]
	public void StringLiterals(string literal, string expected) {
		Assert.Equal(expected, Str(Assert.IsType<BonRecord>(BonParser.Parse("<a>{" + literal + "}"))[0]));
	}

	[Theory]
	[InlineData("-5", -5L)]
	[InlineData("007", 7L)]
	[InlineData("9223372036854775807", long.MaxValue)]
	[InlineData("-9223372036854775808", long.MinValue)]
	public void IntegerLiterals(string literal, long expected) {
		Assert.Equal(expected, Long(Assert.IsType<BonRecord>(BonParser.Parse("<a@I>{" + literal + "}"))[0]));
	}

	[Theory]
	[InlineData("0", 0UL)]
	[InlineData("007", 7UL)]
	[InlineData("9223372036854775808", 9223372036854775808UL)]
	[InlineData("18446744073709551615", ulong.MaxValue)]
	public void UnsignedIntegerLiterals(string literal, ulong expected) {
		Assert.Equal(expected, ULong(Assert.IsType<BonRecord>(BonParser.Parse("<a@U>{" + literal + "}"))[0]));
	}

	[Fact]
	public void UnsignedIntegersAppearOnlyWhereAnnotated() {
		var value = Assert.IsType<BonRecord>(BonParser.Parse(
			"<a@U, b[@U], c[], d, e>{1, [{2} {} {18446744073709551615}], [@U {3}], [@U {4}], 5}"));
		Assert.Equal(1UL, ULong(value["a"]));
		var b = Assert.IsType<BonScalarArray>(value["b"]);
		Assert.Equal(BonScalarType.UInt, b.ElementType);
		Assert.Equal(new ulong?[] { 2, null, ulong.MaxValue }, b.Select(v => v is null ? (ulong?)null : ULong(v)));
		Assert.Equal(3UL, ULong(Assert.IsType<BonScalarArray>(value["c"])[0]));
		Assert.Equal(BonScalarType.UInt, Assert.IsType<BonScalarArray>(value["d"]).InferredType);
		// 型注釈のない整数は常に符号付き整数（仕様 4.3）
		Assert.Equal(5L, Long(value["e"]));
		Assert.Equal(BonScalarType.Int, Assert.IsType<BonScalarArray>(Assert.IsType<BonRecord>(BonParser.Parse("<a>{[{1}]}"))[0]).InferredType);
		var rows = Assert.IsType<BonRecordArray>(BonParser.Parse("<a@U, b>[{1, 1} {2, 2}]"));
		Assert.Equal(2UL, ULong(rows[1][0]));
		Assert.Equal(2L, Long(rows[1][1]));
	}

	[Theory]
	[InlineData("1.", 1.0)]
	[InlineData(".5", 0.5)]
	[InlineData("-.5", -0.5)]
	[InlineData("3.141592653589793238462643", Math.PI)]
	[InlineData("0.1", 0.1)]
	public void DecimalLiterals(string literal, double expected) {
		Assert.Equal(expected, Double(Assert.IsType<BonRecord>(BonParser.Parse("<a@F>{" + literal + "}"))[0]));
	}

	[Theory]
	[InlineData("-0.")]
	[InlineData("-0.0")]
	[InlineData("-.0")]
	public void NegativeZeroDecimal(string literal) {
		var value = Double(Assert.IsType<BonRecord>(BonParser.Parse("<a>{" + literal + "}"))[0]);
		Assert.True(double.IsNegative(value) && value == 0.0);
	}

	[Theory]
	[InlineData("true", true)]
	[InlineData("t", true)]
	[InlineData("真", true)]
	[InlineData("false", false)]
	[InlineData("f", false)]
	[InlineData("偽", false)]
	public void BooleanLiterals(string literal, bool expected) {
		Assert.Equal(expected, Bool(Assert.IsType<BonRecord>(BonParser.Parse("<a@B>{" + literal + "}"))[0]));
	}

	[Fact]
	public void TriviaAroundSymbolsAndComments() {
		const string text = "#{head}#\t< a , #{c}#b[ ] ,c [ ] , d < x > > #{x}# { 1 #{n}# , [ @S { \"s\" } ] , #{blank}# , { 2 } } #{tail}#\r\n";
		var record = Assert.IsType<BonRecord>(BonParser.Parse(text));
		Assert.Equal("<a, b[], c[], d<x>>", record.Schema.ToString());
		Assert.Equal(1, Long(record["a"]));
		var b = Assert.IsType<BonScalarArray>(record["b"]);
		Assert.Equal(BonScalarType.String, b.ElementType);
		Assert.Equal("s", Str(Assert.Single(b)));
		Assert.Null(record["c"]);
		Assert.Equal(2, Long(Assert.IsType<BonRecord>(record["d"])[0]));
	}

	[Fact]
	public void FieldNamesAllowDigitsHyphensAndNonAscii() {
		var record = Assert.IsType<BonRecord>(BonParser.Parse("<123, -a, 名前_x>{1, 2, 3}"));
		Assert.Equal(3, Long(record["名前_x"]));
	}

	[Theory]
	[InlineData("<a>[{} {1} {2}]")]
	[InlineData("<a>[{1} {} {2}]")]
	[InlineData("<a, b>[{1} {2, \"y\"}]")]
	public void InferenceRestartsAfterNull(string text) {
		Assert.IsType<BonRecordArray>(BonParser.Parse(text));
	}

	[Fact]
	public void ScalarArrayTypeFromValueWhenParentUntyped() {
		var record = Assert.IsType<BonRecord>(BonParser.Parse("<x[]>{ [@I {1}] }"));
		Assert.Equal(BonScalarType.Int, Assert.IsType<BonScalarArray>(record["x"]).ElementType);
	}

	[Fact]
	public void EmptyArraysAndNullDiffer() {
		var record = Assert.IsType<BonRecord>(BonParser.Parse("<a, b[x], c>{[], [], }"));
		Assert.Empty(Assert.IsType<BonScalarArray>(record["a"]));
		Assert.Empty(Assert.IsType<BonRecordArray>(record["b"]));
		Assert.Null(record["c"]);
	}

	[Fact]
	public void TopLevelEmptyRecordArray() {
		var array = Assert.IsType<BonRecordArray>(BonParser.Parse("<a>[]"));
		Assert.Empty(array);
	}

	#endregion

	#region エラー

	[Theory]
	[InlineData("BON002", "<id @I>{1}")]
	[InlineData("BON002", "<id@ I>{1}")]
	[InlineData("BON002", "<a>{- 5}")]
	[InlineData("BON002", "<a>{1 2}")]
	[InlineData("BON002", "<a>{1#{c}#2}")]
	[InlineData("BON003", "<a>{\"abc}")]
	[InlineData("BON003", "<a>{1} #{ comment")]
	[InlineData("BON004", "<a>{1")]
	[InlineData("BON004", "<a>{1]")]
	[InlineData("BON004", "<a>[{1}")]
	[InlineData("BON004", "<a, b")]
	[InlineData("BON004", "<a>{1}}")]
	[InlineData("BON005", "<a>[{1}, {2}]")]
	[InlineData("BON005", "<a>{\"x\";}")]
	[InlineData("BON005", "<a, b>{1\"x\"}")]
	[InlineData("BON002", "<a, b>{1 \"x\"}")]
	[InlineData("BON005", "<a, b>{<x>{1}[]}")]
	[InlineData("BON005", "<a>{1} ,")]
	[InlineData("BON005", "<a>{null}")]
	[InlineData("BON006", "<a b>{1}")]
	[InlineData("BON006", "<a, >{1}")]
	[InlineData("BON006", "<, a>{1}")]
	[InlineData("BON006", "<café>{1}")]
	[InlineData("BON006", "<a.b>{1}")]
	[InlineData("BON007", "<a@X>{1}")]
	[InlineData("BON007", "<a@>{1}")]
	[InlineData("BON007", "<a@Int>{1}")]
	[InlineData("BON007", "<a@i>{1}")]
	[InlineData("BON007", "<a@u>{1}")]
	[InlineData("BON007", "<a[@UI]>{}")]
	[InlineData("BON008", "<a>{+5}")]
	[InlineData("BON008", "<a>{.}")]
	[InlineData("BON008", "<a>{-.}")]
	[InlineData("BON008", "<a>{1e3}")]
	[InlineData("BON008", "<a>{1.5E-2}")]
	[InlineData("BON008", "<a>{1.2.3}")]
	[InlineData("BON009", "<a>{9223372036854775808}")]
	[InlineData("BON009", "<a>{-9223372036854775809}")]
	[InlineData("BON009", "<a>{18446744073709551615}")]
	[InlineData("BON009", "<a@I>{18446744073709551615}")]
	[InlineData("BON009", "<a@U>{18446744073709551616}")]
	[InlineData("BON009", "<a@U>{-1}")]
	[InlineData("BON009", "<a[@U]>{[{-1}]}")]
	[InlineData("BON009", "<a>{[@U {18446744073709551616}]}")]
	[InlineData("BON008", "<a@U>{+1}")]
	[InlineData("BON011", "<a@U>{-0}")]
	[InlineData("BON011", "<a>{-0}")]
	[InlineData("BON011", "<a>{-00}")]
	[InlineData("BON012", "<a>{TRUE}")]
	[InlineData("BON012", "<a>{True}")]
	[InlineData("BON012", "<a>{T}")]
	[InlineData("BON012", "<a>{F}")]
	[InlineData("BON013", "")]
	[InlineData("BON013", "  #{only comment}# ")]
	[InlineData("BON013", "{1}")]
	[InlineData("BON013", "[<a>{1}]")]
	[InlineData("BON013", "<a>")]
	[InlineData("BON014", "<a>{1}{2}")]
	[InlineData("BON014", "<a>[] []")]
	[InlineData("BON015", "<a>[@I{1}]")]
	[InlineData("BON016", "<>{}")]
	[InlineData("BON016", "<a, b<>>{}")]
	[InlineData("BON017", "<orderId, orderDate, orderId>{}")]
	[InlineData("BON018", "<a@I[x]>{}")]
	[InlineData("BON018", "<c@S<x>>{}")]
	[InlineData("BON018", "<c<x>@S>{}")]
	[InlineData("BON019", "<a>{{1}}")]
	[InlineData("BON019", "<a>[{{1}}]")]
	[InlineData("BON020", "<a, b>[ <a, b> {1, 2} ]")]
	[InlineData("BON020", "<x<a, b>>{ <a, b>{1, 2} }")]
	[InlineData("BON020", "<x[a, b]>{ [ <a, b> {1, 2} ] }")]
	[InlineData("BON020", "<x[@I]>{ [@I {1}] }")]
	[InlineData("BON020", "<x[@U]>{ [@U {1}] }")]
	[InlineData("BON020", "<x>{ <a>[@I {1}] }")]
	[InlineData("BON021", "<a>[{1} <a> {2}]")]
	[InlineData("BON021", "<x>{[{1} @I {2}]}")]
	[InlineData("BON022", "<a@I>{\"24\"}")]
	[InlineData("BON022", "<a@I>{24.0}")]
	[InlineData("BON022", "<a@F>{24}")]
	[InlineData("BON022", "<a@B>{\"t\"}")]
	[InlineData("BON022", "<a@B>{1}")]
	[InlineData("BON022", "<a@S>{24}")]
	[InlineData("BON022", "<a@U>{1.0}")]
	[InlineData("BON022", "<a@U>{\"1\"}")]
	[InlineData("BON022", "<a@U>{t}")]
	[InlineData("BON022", "<a[@U]>{[{1.}]}")]
	[InlineData("BON022", "<a@U>{[@U {1}]}")]
	[InlineData("BON022", "<a@S>{<x>{1}}")]
	[InlineData("BON022", "<a<x>>{[]}")]
	[InlineData("BON022", "<a[x]>{1}")]
	[InlineData("BON022", "<a[@I]>{[{\"1\"}]}")]
	[InlineData("BON022", "<a>{[@S{1}]}")]
	[InlineData("BON022", "<a>{<b@I>{\"x\"}}")]
	[InlineData("BON023", "<a>[{1} {2.}]")]
	[InlineData("BON023", "<a, b>[{1, \"x\"} {\"2\", \"y\"}]")]
	[InlineData("BON023", "<a>{[{1} {} {\"x\"}]}")]
	[InlineData("BON024", "<a, b>{1, 2, 3}")]
	[InlineData("BON024", "<a>{1, }")]
	[InlineData("BON025", "<a>{[{1, 2}]}")]
	[InlineData("BON025", "<a>{[{,}]}")]
	[InlineData("BON026", "<a>{[{<x>{1}}]}")]
	[InlineData("BON026", "<a>{[{[]}]}")]
	public void InvalidInputReportsErrorCode(string code, string text) {
		Assert.Equal(code, Fail(text).Code);
	}

	[Fact]
	public void DecimalOverflowIsBon010ButUnderflowIsNot() {
		Assert.Equal("BON010", Fail("<a>{" + new string('9', 400) + ".}").Code);
		Assert.Equal(0.0, Double(Assert.IsType<BonRecord>(BonParser.Parse("<a>{." + new string('0', 400) + "1}"))[0]));
	}

	[Theory]
	[InlineData("<a>{\"\0\"}")]
	[InlineData("<a>{1}#{\0}#")]
	public void NullCharacterIsBon001Anywhere(string text) {
		Assert.Equal("BON001", Fail(text).Code);
	}

	[Fact]
	public void UnpairedSurrogateIsBon001() {
		Assert.Equal("BON001", Fail("<a>{\"" + '\uD800' + "\"}").Code);
		Assert.IsType<BonRecord>(BonParser.Parse("<a>{\"\U0001F600\"}"));
	}

	[Fact]
	public void NestedCommentEndsAtFirstClose() {
		Assert.IsType<BonRecord>(BonParser.Parse("<a>{#{a#{b}#1}"));
		Assert.NotNull(Fail("<a>{1}#{a#{b}#c}#"));
	}

	#endregion
}
