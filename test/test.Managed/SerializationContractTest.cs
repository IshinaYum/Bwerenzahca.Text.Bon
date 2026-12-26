using System.Reflection;
using System.Text;
using Bwerenzahca.Text.Bon;

namespace test.Managed;

/// <summary>
/// ソースジェネレーター用の属性とインターフェースの約束事（specs/sourceGenerate.md）を確かめる。
/// </summary>
public class SerializationContractTest {

	[Fact]
	public void ToBon属性の既定値はSerializeBonだけを生成する() {
		var attr = new ToBonAttribute();
		Assert.True(attr.GenSerializeBon);
		Assert.False(attr.GenToBon);
		Assert.False(attr.GenToBonString);
	}

	[Theory]
	[InlineData(typeof(ToBonAttribute))]
	[InlineData(typeof(FromBonAttribute))]
	public void クラス用の属性はクラスにだけ1つ付けられ派生クラスに引き継がれない(Type attributeType) {
		var usage = attributeType.GetCustomAttribute<AttributeUsageAttribute>();
		Assert.NotNull(usage);
		Assert.Equal(AttributeTargets.Class, usage.ValidOn);
		Assert.False(usage.AllowMultiple);
		Assert.False(usage.Inherited);
	}

	/// <summary>生成コードの代わりに、インターフェースを手で実装したクラス。</summary>
	private sealed class Point: ISerializableBon, IToBon, IFromBon<Point> {
		public int X { get; set; }
		public int Y { get; set; }

		public BonSchema MakeBonSchema()
			=> new(BonField.Scalar("X", BonScalarType.Int), BonField.Scalar("Y", BonScalarType.Int));

		public BonRecord ToBon(BonSchema? schema)
			=> new(schema ?? MakeBonSchema(), new BonInt(X), new BonInt(Y));

		public void SerializeBon(Stream outStream, bool withSchema, BonWriterOptions? options = null)
			=> BonEmitter.Write(outStream, options, w => {
				if (withSchema) {
					w.WriteSchema(MakeBonSchema());
				}
				w.BeginRecord();
				w.WriteInt(X);
				w.WriteInt(Y);
				w.EndRecord();
			});

		public static Point FromBon(IBonValue value) {
			var record = (BonRecord)value;
			return new Point {
				X = ((IBonScalarValue)record["X"]!).ToInt(),
				Y = ((IBonScalarValue)record["Y"]!).ToInt(),
			};
		}
	}

	private static T ReadAs<T>(IBonValue value) where T: IFromBon<T> => T.FromBon(value);

	[Fact]
	public void インターフェース経由で書き出しと読み込みができる() {
		var src = new Point { X = 1, Y = -2 };

		using var stream = new MemoryStream();
		((ISerializableBon)src).SerializeBon(stream, withSchema: true);
		var dst = ReadAs<Point>(BonParser.Parse(Encoding.UTF8.GetString(stream.ToArray())));

		Assert.Equal(src.X, dst.X);
		Assert.Equal(src.Y, dst.Y);
	}

	[Fact]
	public void ToBonにスキーマを渡すとそのスキーマを使う() {
		IToBon src = new Point { X = 3, Y = 4 };
		var schema = src.MakeBonSchema();

		Assert.Same(schema, src.ToBon(schema).Schema);
	}
}
