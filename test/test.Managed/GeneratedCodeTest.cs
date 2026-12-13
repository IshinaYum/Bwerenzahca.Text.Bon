using System.Runtime.Serialization;
using System.Text;
using Bwerenzahca.Text.Bon;

namespace test.Managed;

/// <summary>
/// ソースジェネレーターが生成した変換コードの、実行時の振る舞い（specs/sourceGenerate.md）を確かめる。
/// </summary>
public partial class GeneratedCodeTest {

	public enum Color { Red, Green }

	[ToBon(GenToBon = true, GenToBonString = true), FromBon]
	public partial class Item {
		public int Id { get; set; }
		public string? Name { get; set; }
	}

	[ToBon(GenToBon = true, GenToBonString = true), FromBon]
	public partial class Everything {
		public bool Flag { get; set; }
		public long Signed { get; set; }
		public ulong Unsigned { get; set; }
		public double Real { get; set; }
		public string Text { get; set; } = "";
		public Color Color { get; set; }
		public DateOnly Date { get; set; }
		public TimeOnly Time { get; set; }
		public DateTime DateTime { get; set; }
		public DateTimeOffset Offset { get; set; }
		public Guid Guid { get; set; }
		public int? NullInt { get; set; }
		public string? NullText { get; set; }
		public int?[] Numbers { get; set; } = [];
		public List<string> Tags { get; set; } = [];
		public Item? Child { get; set; }
		public List<Item> Items { get; set; } = [];
		public Dictionary<string, int> Map { get; set; } = [];
		public Item? NullChild { get; set; }
	}

	[ToBon(GenToBonString = true), FromBon]
	public partial class Attributed {
		[DataMember(Name = "renamed")]
		private int hidden;

		[IgnoreDataMember]
		public int Ignored { get; set; } = 5;

		public string Visible { get; set; } = "default";

		public int GetHidden() => hidden;
		public void SetHidden(int value) => hidden = value;
	}

	private static Everything CreateEverything() => new() {
		Flag = true,
		Signed = long.MinValue,
		Unsigned = ulong.MaxValue,
		Real = -1.5,
		Text = "引用符\"と,改行\nと{}[]<>",
		Color = Color.Green,
		Date = new DateOnly(2026, 1, 2),
		Time = new TimeOnly(3, 4, 5, 678),
		DateTime = new DateTime(2026, 1, 2, 3, 4, 5),
		Offset = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(9)),
		Guid = new Guid("00112233-4455-6677-8899-aabbccddeeff"),
		Numbers = [1, null, -3],
		Tags = ["a", "", "\""],
		Child = new Item { Id = 1, Name = "child" },
		Items = [new Item { Id = 2 }, new Item { Id = 3, Name = "x" }],
		Map = new Dictionary<string, int> { ["one"] = 1, ["two"] = 2 },
	};

	private static void AssertEverything(Everything expected, Everything actual) {
		Assert.Equal(expected.Flag, actual.Flag);
		Assert.Equal(expected.Signed, actual.Signed);
		Assert.Equal(expected.Unsigned, actual.Unsigned);
		Assert.Equal(expected.Real, actual.Real);
		Assert.Equal(expected.Text, actual.Text);
		Assert.Equal(expected.Color, actual.Color);
		Assert.Equal(expected.Date, actual.Date);
		Assert.Equal(expected.Time, actual.Time);
		Assert.Equal(expected.DateTime, actual.DateTime);
		Assert.Equal(expected.Offset, actual.Offset);
		Assert.Equal(expected.Offset.Offset, actual.Offset.Offset);
		Assert.Equal(expected.Guid, actual.Guid);
		Assert.Null(actual.NullInt);
		Assert.Null(actual.NullText);
		Assert.Equal(expected.Numbers, actual.Numbers);
		Assert.Equal(expected.Tags, actual.Tags);
		Assert.NotNull(actual.Child);
		Assert.Equal((expected.Child!.Id, expected.Child.Name), (actual.Child.Id, actual.Child.Name));
		Assert.Equal(expected.Items.Select(i => (i.Id, i.Name)), actual.Items.Select(i => (i.Id, i.Name)));
		Assert.Equal(expected.Map, actual.Map);
		Assert.Null(actual.NullChild);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void ストリームに書き出したBONから同じ内容を読み込める(bool indented) {
		var source = CreateEverything();

		using var stream = new MemoryStream();
		source.SerializeBon(stream, withSchema: true, new BonWriterOptions { Indented = indented });
		var actual = Everything.FromBon(BonParser.Parse(Encoding.UTF8.GetString(stream.ToArray())));

		AssertEverything(source, actual);
	}

	[Fact]
	public void BONのレコードに変換して同じ内容を読み込める() {
		var source = CreateEverything();

		AssertEverything(source, Everything.FromBon(source.ToBon(null)));
	}

	[Fact]
	public void 文字列への書き出しはスキーマの有無を選べて末尾の空欄を省略する() {
		var item = new Item { Id = 1 };

		Assert.Equal("<Id@I,Name@S>{1}", item.ToBonString(withSchema: true));
		Assert.Equal("{1}", item.ToBonString(withSchema: false));
	}

	[Fact]
	public void DataMemberとIgnoreDataMemberに従って入出力する() {
		var source = new Attributed { Ignored = 99, Visible = "v" };
		source.SetHidden(7);

		var record = Assert.IsType<BonRecord>(BonParser.Parse(source.ToBonString(withSchema: true)));
		Assert.Equal(["Visible", "renamed"], record.Schema.Select(f => f.Name).Order(StringComparer.Ordinal));

		var actual = Attributed.FromBon(record);
		Assert.Equal(7, actual.GetHidden());
		Assert.Equal("v", actual.Visible);
		Assert.Equal(5, actual.Ignored);
	}

	[Fact]
	public void 順序違いと未知のフィールドを受け入れ足りないフィールドは既定値のままにする() {
		var item = Item.FromBon(BonParser.Parse("<Unknown@I,Name@S,Id@I>{9,\"n\",4}"));
		Assert.Equal((4, "n"), (item.Id, item.Name));

		Assert.Equal("default", Attributed.FromBon(BonParser.Parse("<renamed@I>{1}")).Visible);
	}

	[Fact]
	public void null不可のメンバーに空欄を読み込むと例外を投げる() {
		Assert.Throws<ArgumentNullException>(() => Item.FromBon(BonParser.Parse("<Id@I,Name@S>{,\"n\"}")));
		Assert.Throws<ArgumentNullException>(() => Attributed.FromBon(BonParser.Parse("<Visible@S,renamed@I>{,1}")));
	}

	[Fact]
	public void 変換できない型と範囲外の整数は例外を投げる() {
		Assert.Throws<InvalidCastException>(() => Item.FromBon(BonParser.Parse("<Id@S>{\"1\"}")));
		Assert.Throws<OverflowException>(() => Item.FromBon(BonParser.Parse("<Id@I>{2147483648}")));
	}
}
