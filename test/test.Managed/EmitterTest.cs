using System.Text;
using Bwerenzahca.Text.Bon;

namespace test.Managed;

/// <summary>
/// <see cref="BonEmitter"/>（生成コード用の書き出しヘルパー）の振る舞いを確かめる。
/// </summary>
public class EmitterTest {

	private static readonly BonSchema PointSchema = new(
		BonField.Scalar("x", BonScalarType.Int),
		BonField.Scalar("y", BonScalarType.Int));

	/// <summary>
	/// 入れ子のレコード・レコード配列・スカラー配列・空欄・各スカラー型を含む値。
	/// 同じ内容を <see cref="WriteSample"/> で書く
	/// </summary>
	private static BonRecord SampleRecord() {
		var schema = new BonSchema(
			BonField.Scalar("name", BonScalarType.String),
			BonField.Scalar("ok", BonScalarType.Bool),
			BonField.Scalar("rate", BonScalarType.Float),
			BonField.Scalar("big", BonScalarType.UInt),
			BonField.Untyped("memo"),
			BonField.Record("pos", PointSchema),
			BonField.RecordArray("path", PointSchema),
			BonField.ScalarArray("tags", BonScalarType.String),
			BonField.ScalarArray("any", null),
			BonField.Untyped("child"),
			BonField.Scalar("tail", BonScalarType.Int));
		return new BonRecord(schema,
			new BonString("a\"b"),
			new BonBool(true),
			new BonDouble(1e21),
			new BonULong(ulong.MaxValue),
			null,
			new BonRecord(PointSchema, new BonInt(1), null),
			new BonRecordArray(PointSchema, new BonRecord(PointSchema, new BonInt(1), new BonInt(2)), new BonRecord(PointSchema)),
			new BonScalarArray(BonScalarType.String, new BonString("p"), null),
			new BonScalarArray(BonScalarType.Int, new BonInt(-3)),
			new BonRecordArray(PointSchema, new BonRecord(PointSchema, new BonInt(5))),
			null);
	}

	private static void WriteSample(BonEmitter w) {
		var sample = SampleRecord();
		w.WriteSchema(sample.Schema);
		w.BeginRecord();
		w.WriteString("a\"b");
		w.WriteBool(true);
		w.WriteFloat(1e21);
		w.WriteUInt(ulong.MaxValue);
		w.WriteNull();
		w.BeginRecord();
		w.WriteInt(1);
		w.WriteNull();
		w.EndRecord();
		w.BeginRecordArray();
		w.BeginRecord();
		w.WriteInt(1);
		w.WriteInt(2);
		w.EndRecord();
		w.BeginRecord();
		w.EndRecord();
		w.EndRecordArray();
		w.BeginScalarArray();
		w.WriteString("p");
		w.WriteString(null);
		w.EndScalarArray();
		w.BeginScalarArray(BonScalarType.Int);
		w.WriteInt(-3);
		w.EndScalarArray();
		w.WriteSchema(PointSchema);
		w.BeginRecordArray();
		w.BeginRecord();
		w.WriteInt(5);
		w.EndRecord();
		w.EndRecordArray();
		w.WriteNull();
		w.EndRecord();
	}

	[Fact]
	public void 既定では整形せずBonWriterと同じ文字列になる() {
		var text = BonEmitter.WriteToString(null, WriteSample);

		Assert.Equal(BonWriter.Write(SampleRecord()), text);
		Assert.DoesNotContain('\n', text);
		Assert.DoesNotContain('\t', text);
	}

	[Theory]
	[InlineData("\t", "\n")]
	[InlineData("  ", "\r\n")]
	public void 整形してもBonWriterと同じ文字列になる(string indent, string newLine) {
		var options = new BonWriterOptions { Indented = true, IndentText = indent, NewLine = newLine };

		var text = BonEmitter.WriteToString(options, WriteSample);

		Assert.Equal(BonWriter.Write(SampleRecord(), options), text);
		Assert.EndsWith(newLine, text);
	}

	[Fact]
	public void 書いた文字列を読み戻すと同じ値になる() {
		var text = BonEmitter.WriteToString(null, WriteSample);

		Assert.Equal(BonWriter.Write(SampleRecord()), BonWriter.Write(BonParser.Parse(text)));
	}

	[Fact]
	public void レコード末尾の空欄は省略し途中の空欄は残す() {
		var text = BonEmitter.WriteToString(null, w => {
			w.BeginRecord();
			w.WriteNull();
			w.WriteInt(1);
			w.WriteNull();
			w.WriteNull();
			w.WriteInt(2);
			w.WriteNull();
			w.WriteString(null);
			w.EndRecord();
		});

		Assert.Equal("{,1,,,2}", text);
	}

	[Fact]
	public void ストリームにはBOMなしUTF8で書きストリームを閉じない() {
		using var stream = new MemoryStream();

		BonEmitter.Write(stream, null, w => {
			w.WriteSchema(new BonSchema(BonField.Scalar("s", BonScalarType.String)));
			w.BeginRecord();
			w.WriteString("あ");
			w.EndRecord();
		});

		Assert.True(stream.CanWrite);
		Assert.Equal(Encoding.UTF8.GetBytes("<s@S>{\"あ\"}"), stream.ToArray());
	}

	public static TheoryData<Action<BonEmitter>> UnwritableValues => new() {
		w => w.WriteFloat(double.NaN),
		w => w.WriteFloat(double.PositiveInfinity),
		w => w.WriteString("a\0b"),
		w => w.WriteString("\ud800"),
	};

	private static void WriteWithBadValueLast(BonEmitter w, Action<BonEmitter> bad) {
		w.WriteSchema(new BonSchema(BonField.Untyped("a"), BonField.Untyped("b")));
		w.BeginRecord();
		w.WriteInt(1);
		bad(w);
		w.EndRecord();
	}

	[Theory]
	[MemberData(nameof(UnwritableValues))]
	public void 事前検査ありなら書き出せない値があるときストリームに何も書かない(Action<BonEmitter> bad) {
		using var stream = new MemoryStream();
		var options = new BonWriterOptions { ValidateBeforeWrite = true };

		Assert.Throws<ArgumentException>(() => BonEmitter.Write(stream, options, w => WriteWithBadValueLast(w, bad)));
		Assert.Equal(0, stream.Length);
	}

	[Theory]
	[MemberData(nameof(UnwritableValues))]
	public void 事前検査なしでも書き出せない値は例外になる(Action<BonEmitter> bad) {
		using var stream = new MemoryStream();

		Assert.Throws<ArgumentException>(() => BonEmitter.Write(stream, null, w => WriteWithBadValueLast(w, bad)));
		Assert.Throws<ArgumentException>(() => BonEmitter.WriteToString(null, w => WriteWithBadValueLast(w, bad)));
	}

	[Fact]
	public void 事前検査ありでも正しい値なら一度だけ書く() {
		using var stream = new MemoryStream();
		var options = new BonWriterOptions { ValidateBeforeWrite = true };

		BonEmitter.Write(stream, options, w => {
			w.BeginRecord();
			w.WriteInt(1);
			w.EndRecord();
		});

		Assert.Equal("{1}", Encoding.UTF8.GetString(stream.ToArray()));
	}

	[Fact]
	public void 不正なオプションは例外になる() {
		Assert.Throws<ArgumentException>(() => new BonEmitter(TextWriter.Null, new BonWriterOptions { NewLine = "\r" }));
		Assert.Throws<ArgumentException>(() => new BonEmitter(TextWriter.Null, new BonWriterOptions { IndentText = "x" }));
	}

	public static TheoryData<Action<BonEmitter>> WrongOrders => new() {
		w => w.EndRecord(),
		w => { w.BeginRecord(); w.EndRecordArray(); },
		w => { w.BeginRecordArray(); w.WriteInt(1); },
		w => { w.BeginRecordArray(); w.WriteNull(); },
		w => { w.BeginRecordArray(); w.BeginRecordArray(); },
		w => { w.BeginRecordArray(); w.WriteSchema(PointSchema); },
		w => { w.BeginScalarArray(); w.BeginRecord(); },
		w => { w.BeginRecord(); w.WriteSchema(PointSchema); w.WriteInt(1); },
		w => { w.BeginRecord(); w.WriteSchema(PointSchema); w.EndRecord(); },
		w => w.WriteInt(1),
		w => { w.BeginRecord(); w.EndDocument(); },
	};

	[Theory]
	[MemberData(nameof(WrongOrders))]
	public void 呼び出し順の誤りは例外になる(Action<BonEmitter> wrong) {
		var emitter = new BonEmitter(TextWriter.Null);

		Assert.Throws<InvalidOperationException>(() => wrong(emitter));
	}
}
