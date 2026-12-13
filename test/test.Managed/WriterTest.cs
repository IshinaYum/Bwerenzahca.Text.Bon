using System.Text;
using Bwerenzahca.Text.Bon;

namespace test.Managed;

public class WriterTest {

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

	private static readonly BonWriterOptions Indented = new() { Indented = true };

	/// <summary>
	/// 2つの値が同じデータを表すか調べる。小数はビット単位で比べる（-0.0 と 0.0 を区別する）
	/// </summary>
	private static void AssertSameValue(IBonValue? expected, IBonValue? actual) {
		if (expected is null) {
			Assert.Null(actual);
			return;
		}
		Assert.NotNull(actual);
		Assert.Equal(expected.BonType, actual.BonType);
		switch (expected) {
		case BonRecord record: {
				var other = Assert.IsType<BonRecord>(actual);
				Assert.Equal(record.Schema, other.Schema);
				for (var i = 0; i < record.Count; i++) {
					AssertSameValue(record[i], other[i]);
				}
				break;
			}
		case BonRecordArray records: {
				var other = Assert.IsType<BonRecordArray>(actual);
				Assert.Equal(records.Schema, other.Schema);
				Assert.Equal(records.Count, other.Count);
				for (var i = 0; i < records.Count; i++) {
					AssertSameValue(records[i], other[i]);
				}
				break;
			}
		case BonScalarArray scalars: {
				var other = Assert.IsType<BonScalarArray>(actual);
				Assert.Equal(scalars.InferredType, other.InferredType);
				Assert.Equal(scalars.Count, other.Count);
				for (var i = 0; i < scalars.Count; i++) {
					AssertSameValue(scalars[i], other[i]);
				}
				break;
			}
		case IBonScalarValue scalar: {
				var other = Assert.IsAssignableFrom<IBonScalarValue>(actual);
				switch (scalar.BonType) {
				case BonType.Bool: Assert.Equal(scalar.ToBool(), other.ToBool()); break;
				case BonType.Int: Assert.Equal(scalar.ToLong(), other.ToLong()); break;
				case BonType.UInt: Assert.Equal(scalar.ToULong(), other.ToULong()); break;
				case BonType.Float: Assert.Equal(BitConverter.DoubleToInt64Bits(scalar.ToDouble()), BitConverter.DoubleToInt64Bits(other.ToDouble())); break;
				case BonType.String: Assert.Equal(scalar.ToStr(), other.ToStr()); break;
				}
				break;
			}
		}
	}

	/// <summary>
	/// 書き出して読み直すと同じ値になり、もう一度書き出すと同じテキストになることを確かめる
	/// </summary>
	private static void AssertRoundTrip(IBonValue value) {
		foreach (var options in new[] { new BonWriterOptions(), Indented, new BonWriterOptions { Indented = true, IndentText = "  ", NewLine = "\r\n" } }) {
			var text = BonWriter.Write(value, options);
			var reparsed = BonParser.Parse(text);
			AssertSameValue(value, reparsed);
			Assert.Equal(text, BonWriter.Write(reparsed, options));
		}
	}

	/// <summary>
	/// 両言語で共通の確認用データ。C++ のテスト（test.Native）でも同じ値から同じテキストを得る
	/// </summary>
	private static BonRecord MixedSample() {
		var child = new BonSchema(BonField.Untyped("x"), BonField.Untyped("y"));
		var row = new BonSchema(BonField.Untyped("k"), BonField.Untyped("v"));
		var schema = new BonSchema(
			BonField.Scalar("id", BonScalarType.Int),
			BonField.Untyped("name"),
			BonField.ScalarArray("tags", BonScalarType.String),
			BonField.Scalar("score", BonScalarType.Float),
			BonField.Scalar("ok", BonScalarType.Bool),
			BonField.Record("child", child),
			BonField.RecordArray("rows", row),
			BonField.Untyped("any"),
			BonField.ScalarArray("list"),
			BonField.Untyped("tail"));
		return new BonRecord(schema,
			new BonLong(1),
			new BonString("say \"hi\" #{x}#"),
			new BonScalarArray(null, new BonString("a"), null),
			new BonDouble(-0.0),
			new BonBool(true),
			new BonRecord(child, null, new BonLong(2)),
			new BonRecordArray(row, new BonRecord(row, new BonLong(1), new BonString("x")), new BonRecord(row)),
			null,
			new BonScalarArray(BonScalarType.Float, new BonDouble(0.5), new BonDouble(1e20)),
			null);
	}

	private const string MixedCompact =
		"<id@I,name,tags[@S],score@F,ok@B,child<x,y>,rows[k,v],any,list[],tail>"
		+ "{1,\"say \"\"hi\"\" #{x}#\",[{\"a\"}{}],-0.0,t,{,2},[{1,\"x\"}{}],,[@F{0.5}{100000000000000000000.0}]}";

	private const string MixedIndented =
		"<id@I, name, tags[@S], score@F, ok@B, child<x, y>, rows[k, v], any, list[], tail>"
		+ "{1, \"say \"\"hi\"\" #{x}#\", [{\"a\"} {}], -0.0, t, {, 2}, [\n"
		+ "\t{1, \"x\"}\n"
		+ "\t{}\n"
		+ "], , [@F {0.5} {100000000000000000000.0}]}\n";

	#region 基準例

	[Theory]
	[InlineData("001.bon")]
	[InlineData("002.bon")]
	[InlineData("003.bon")]
	public void ExamplesRoundTrip(string name) {
		AssertRoundTrip(BonParser.ParseFile(ExamplePath(name)));
	}

	[Fact]
	public void Example002WritesIndented() {
		var expected = """
			<orderId@I, orderDate@S, customer<id@I, name@S, tel@S, zip@S, addr@S>, details[seq@I, itemCode@S, quantity@I, price@I]>[
				{100145, "2026-12-02", {3246, "Alice Johnson", "110-1234-1234", "001-0001", "札幌市北区北６条西１丁目１－１"}, [
					{1, "A038929", 1, 1980}
					{2, "A003148", 2, 598}
					{3, "B320330", 1, 3980}
				]}
				{100146, "2026-12-02", {3247, "Bob Smith", "119-0000-1111", "001-0002", "札幌市北区北６条西２丁目３－４"}, [
					{1, "A083221", 1, 4980}
					{2, "A770735", 1, 1200}
					{3, "B000529", 10, 980}
					{4, "A526991", 2, 3980}
				]}
			]

			""".ReplaceLineEndings("\n");
		Assert.Equal(expected, BonWriter.Write(BonParser.ParseFile(ExamplePath("002.bon")), Indented));
	}

	[Fact]
	public void Example001WritesSchemasOnValueSide() {
		var text = BonWriter.Write(BonParser.ParseFile(ExamplePath("001.bon")));
		Assert.StartsWith("<orderId,orderDate,customer,details>[{100145,\"2026-12-02\",<id,name,tel,zip,addr>{3246,\"Bob Smith\",", text);
		Assert.Contains("<seq,itemCode,quantity,price>[{1,\"A038929\",1,1980}{2,\"A003148\",2,598}", text);
	}

	[Fact]
	public void Example003WritesScalarArrays() {
		var value = BonParser.ParseFile(ExamplePath("003.bon"));
		Assert.Equal(
			"<a[@I],b[],c,d,null,emptyIsOk[foo@S,bar@S]>{[{2}{3}{5}{7}{11}{13}{17}{19}{23}],[@S{\"fooooo\"}{\"baaaaa\"}],[@I{1}{1}{1}{1}],[{-1.0}{-2.0}],[{}{}{}],[]}",
			BonWriter.Write(value));
		Assert.Equal(
			"<a[@I], b[], c, d, null, emptyIsOk[foo@S, bar@S]>{[{2} {3} {5} {7} {11} {13} {17} {19} {23}], [@S {\"fooooo\"} {\"baaaaa\"}], [@I {1} {1} {1} {1}], [{-1.0} {-2.0}], [{} {} {}], []}\n",
			BonWriter.Write(value, Indented));
	}

	[Fact]
	public void MixedSampleMatchesNativeOutput() {
		var value = MixedSample();
		Assert.Equal(MixedCompact, BonWriter.Write(value));
		Assert.Equal(MixedIndented, BonWriter.Write(value, Indented));
		AssertRoundTrip(value);
	}

	#endregion

	#region 空欄

	[Fact]
	public void NullsAreWrittenAsBlanksAndTrailingNullsAreOmitted() {
		var schema = new BonSchema(BonField.Untyped("a"), BonField.Untyped("b"), BonField.Untyped("c"));
		var cases = new (IBonValue?[] Values, string Text)[] {
			([new BonLong(1), new BonLong(2), new BonLong(3)], "{1,2,3}"),
			([new BonLong(1), null, new BonLong(3)], "{1,,3}"),
			([null, new BonLong(2), new BonLong(3)], "{,2,3}"),
			([new BonLong(1), new BonLong(2), null], "{1,2}"),
			([new BonLong(1), null, null], "{1}"),
			([new BonLong(1), new BonString("")], "{1,\"\"}"),
			([null, null, new BonScalarArray(null)], "{,,[]}"),
			([], "{}"),
		};
		foreach (var (values, text) in cases) {
			var record = new BonRecord(schema, values);
			Assert.Equal("<a,b,c>" + text, BonWriter.Write(record));
			AssertRoundTrip(record);
		}
	}

	[Fact]
	public void EmptyArraysAndNullElementsRoundTrip() {
		var row = new BonSchema(BonField.Untyped("v"));
		var schema = new BonSchema(BonField.Untyped("rows"), BonField.Untyped("scalars"), BonField.ScalarArray("typed", BonScalarType.Int));
		var record = new BonRecord(schema,
			new BonRecordArray(row),
			new BonScalarArray(null, null, null),
			new BonScalarArray(BonScalarType.Int, null, new BonLong(-5), null));
		Assert.Equal("<rows,scalars,typed[@I]>{<v>[],[{}{}],[{}{-5}{}]}", BonWriter.Write(record));
		AssertRoundTrip(record);
		Assert.Equal("<v>[]\n", BonWriter.Write(new BonRecordArray(row), Indented));
		AssertRoundTrip(new BonRecordArray(row));
	}

	#endregion

	#region スキーマの配置

	[Fact]
	public void ScalarArrayAnnotationIsNotDuplicated() {
		var schema = new BonSchema(BonField.ScalarArray("typed", BonScalarType.Int), BonField.ScalarArray("open"), BonField.Untyped("free"));
		var ints = new BonScalarArray(BonScalarType.Int, new BonLong(1));
		var record = new BonRecord(schema, ints, ints, ints);
		// 親で型を指定した typed には書かず、指定のない open と free には値側に書く（仕様 6.4）
		Assert.Equal("<typed[@I],open[],free>{[{1}],[@I{1}],[@I{1}]}", BonWriter.Write(record));
		AssertRoundTrip(record);
	}

	[Fact]
	public void NestedRecordsInUntypedFieldsGetValueSideSchemas() {
		var inner = new BonSchema(BonField.Scalar("x", BonScalarType.Int));
		var outer = new BonSchema(BonField.Untyped("r"), BonField.Untyped("a"), BonField.Record("n", inner), BonField.RecordArray("m", inner));
		var record = new BonRecord(outer,
			new BonRecord(inner, new BonLong(1)),
			new BonRecordArray(inner, new BonRecord(inner, new BonLong(2))),
			new BonRecord(inner, new BonLong(3)),
			new BonRecordArray(inner, new BonRecord(inner, new BonLong(4))));
		Assert.Equal("<r,a,n<x@I>,m[x@I]>{<x@I>{1},<x@I>[{2}],{3},[{4}]}", BonWriter.Write(record));
		AssertRoundTrip(record);
	}

	[Fact]
	public void DeeplyNestedRecordArraysAreIndentedPerLevel() {
		var leaf = new BonSchema(BonField.Untyped("v"));
		var mid = new BonSchema(BonField.RecordArray("leaves", leaf));
		var top = new BonRecordArray(new BonSchema(BonField.Untyped("mids")),
			new BonRecord(new BonSchema(BonField.Untyped("mids")), [
				new BonRecordArray(mid, new BonRecord(mid, [new BonRecordArray(leaf, new BonRecord(leaf, new BonLong(1)))]))]));
		var options = new BonWriterOptions { Indented = true, IndentText = "  ", NewLine = "\r\n" };
		Assert.Equal(
			"<mids>[\r\n  {<leaves[v]>[\r\n    {[\r\n      {1}\r\n    ]}\r\n  ]}\r\n]\r\n",
			BonWriter.Write(top, options));
		AssertRoundTrip(top);
	}

	#endregion

	#region リテラル

	[Theory]
	[InlineData(24.0, "24.0")]
	[InlineData(-0.0, "-0.0")]
	[InlineData(0.0, "0.0")]
	[InlineData(0.5, "0.5")]
	[InlineData(-1.0, "-1.0")]
	[InlineData(0.1, "0.1")]
	[InlineData(3.14159265, "3.14159265")]
	[InlineData(1e20, "100000000000000000000.0")]
	[InlineData(1.5e-7, "0.00000015")]
	[InlineData(123456.789e3, "123456789.0")]
	public void DoublesAreWrittenWithDecimalPointAndNoExponent(double value, string expected) {
		var record = new BonRecord(new BonSchema(BonField.Scalar("f", BonScalarType.Float)), new BonDouble(value));
		Assert.Equal("<f@F>{" + expected + "}", BonWriter.Write(record));
		AssertRoundTrip(record);
	}

	[Fact]
	public void ExtremeDoublesRoundTrip() {
		var schema = new BonSchema(BonField.Untyped("f"));
		foreach (var value in new[] { double.MaxValue, double.MinValue, double.Epsilon, -double.Epsilon, 2.2250738585072014E-308, Math.PI, 1.0 / 3.0 }) {
			var record = new BonRecord(schema, new BonDouble(value));
			Assert.DoesNotContain("E", BonWriter.Write(record));
			AssertRoundTrip(record);
		}
	}

	[Fact]
	public void UnsignedIntegersRoundTripAndMatchNativeOutput() {
		var schema = new BonSchema(BonField.Scalar("u", BonScalarType.UInt), BonField.ScalarArray("list", BonScalarType.UInt), BonField.ScalarArray("any"), BonField.Untyped("v"));
		var record = new BonRecord(schema,
			new BonULong(ulong.MaxValue),
			new BonScalarArray(BonScalarType.UInt, new BonULong(0), null, new BonULong(9223372036854775808UL)),
			new BonScalarArray(BonScalarType.UInt, new BonULong(1)),
			new BonScalarArray(BonScalarType.UInt));
		Assert.Equal("<u@U,list[@U],any[],v>{18446744073709551615,[{0}{}{9223372036854775808}],[@U{1}],[@U]}", BonWriter.Write(record));
		AssertRoundTrip(record);
		var reparsed = Assert.IsType<BonRecord>(BonParser.Parse(BonWriter.Write(record)));
		Assert.Equal(ulong.MaxValue, Assert.IsType<BonULong>(reparsed["u"]).Value);
		Assert.Equal(BonScalarType.UInt, Assert.IsType<BonScalarArray>(reparsed["v"]).ElementType);
	}

	[Fact]
	public void IntegersAndBooleansUseCanonicalForms() {
		var schema = new BonSchema(BonField.Untyped("a"), BonField.Untyped("b"), BonField.Untyped("c"), BonField.Untyped("d"), BonField.Untyped("e"));
		var record = new BonRecord(schema, new BonLong(long.MinValue), new BonLong(long.MaxValue), new BonInt(0), new BonBool(true), new BonBool(false));
		Assert.Equal("<a,b,c,d,e>{-9223372036854775808,9223372036854775807,0,t,f}", BonWriter.Write(record));
		AssertRoundTrip(record);
	}

	[Theory]
	[InlineData("", "\"\"")]
	[InlineData("\"", "\"\"\"\"")]
	[InlineData("say \"hello\"", "\"say \"\"hello\"\"\"")]
	[InlineData("a\\b", "\"a\\b\"")]
	[InlineData("#{ not a comment }#", "\"#{ not a comment }#\"")]
	[InlineData("line1\r\nline2\n\t", "\"line1\r\nline2\n\t\"")]
	[InlineData("札幌市　😀", "\"札幌市　😀\"")]
	public void StringsAreQuotedAndRoundTrip(string value, string expected) {
		var record = new BonRecord(new BonSchema(BonField.Scalar("s", BonScalarType.String)), new BonString(value));
		Assert.Equal("<s@S>{" + expected + "}", BonWriter.Write(record));
		AssertRoundTrip(record);
	}

	#endregion

	#region 書き出せない値

	[Fact]
	public void RejectsValuesThatCannotBeWritten() {
		var untyped = new BonSchema(BonField.Untyped("v"));
		Assert.Throws<ArgumentNullException>(() => BonWriter.Write(null!));
		Assert.Throws<ArgumentException>(() => BonWriter.Write(new BonLong(1)));
		Assert.Throws<ArgumentException>(() => BonWriter.Write(new BonScalarArray(BonScalarType.Int, new BonLong(1))));
		foreach (var bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity }) {
			Assert.Throws<ArgumentException>(() => BonWriter.Write(new BonRecord(untyped, new BonDouble(bad))));
		}
		foreach (var bad in new[] { "a\0b", "\uD800", "a\uDC00b", "\uDE00\uD83D" }) {
			Assert.Throws<ArgumentException>(() => BonWriter.Write(new BonRecord(untyped, new BonString(bad))));
		}
		Assert.Throws<ArgumentException>(() => BonWriter.Write(new BonRecord(untyped, [new BonScalarArray(null, new BonDouble(double.NaN))])));
	}

	[Fact]
	public void RejectsInvalidOptions() {
		var record = new BonRecord(new BonSchema(BonField.Untyped("v")));
		Assert.Throws<ArgumentException>(() => BonWriter.Write(record, new BonWriterOptions { IndentText = "　" }));
		Assert.Throws<ArgumentException>(() => BonWriter.Write(record, new BonWriterOptions { IndentText = "x" }));
		Assert.Throws<ArgumentException>(() => BonWriter.Write(record, new BonWriterOptions { NewLine = "\r" }));
		Assert.Throws<ArgumentException>(() => BonWriter.Write(record, new BonWriterOptions { NewLine = " " }));
		Assert.Throws<ArgumentNullException>(() => BonWriter.Write(record, new BonWriterOptions { IndentText = null! }));
	}

	[Fact]
	public void FailedWriteLeavesOutputUntouched() {
		var record = new BonRecord(new BonSchema(BonField.Untyped("a"), BonField.Untyped("b")), new BonLong(1), new BonDouble(double.NaN));
		using var stream = new MemoryStream();
		Assert.Throws<ArgumentException>(() => BonWriter.Write(stream, record));
		Assert.Equal(0, stream.Length);
		using var writer = new StringWriter();
		Assert.Throws<ArgumentException>(() => BonWriter.Write(writer, record));
		Assert.Equal("", writer.ToString());
	}

	#endregion

	#region 出力先

	[Fact]
	public void StreamAndFileAreUtf8WithoutBom() {
		var value = BonParser.ParseFile(ExamplePath("001.bon"));
		var expected = BonWriter.Write(value, Indented);

		using var stream = new MemoryStream();
		BonWriter.Write(stream, value, Indented);
		var bytes = stream.ToArray();
		Assert.False(bytes.AsSpan().StartsWith(new byte[] { 0xEF, 0xBB, 0xBF }));
		Assert.Equal(expected, Encoding.UTF8.GetString(bytes));

		var path = Path.Combine(Path.GetTempPath(), $"bon-writer-{Guid.NewGuid():N}.bon");
		try {
			BonWriter.WriteFile(path, value, Indented);
			Assert.Equal(bytes, File.ReadAllBytes(path));
			AssertSameValue(value, BonParser.ParseFile(path));
		} finally {
			File.Delete(path);
		}

		using var writer = new StringWriter();
		BonWriter.Write(writer, value, Indented);
		Assert.Equal(expected, writer.ToString());
	}

	#endregion
}
