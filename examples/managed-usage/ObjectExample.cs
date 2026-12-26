using Bwerenzahca.Text.Bon;

namespace Bon.UsageExample;

/// <summary>
/// オブジェクトを読み書きする
/// </summary>
internal static partial class ObjectExample {

	public static void Run() {
		var order = new Order {
			Id = 1,
			Customer = "Alice",
			Items = [new Item { Code = "A-01", Price = 1980 }],
		};

		var path = Path.Combine(AppContext.BaseDirectory, "order.bon");

		// 書き出し
		using (var output = File.Create(path)) {
			order.SerializeBon(output, withSchema: true);
		}

		// 読み込み
		var loaded = Order.FromBon(BonParser.ParseFile(path));
		Console.WriteLine($"{loaded.Customer}: {loaded.Items[0].Price}");
	}

	[ToBon, FromBon]
	public partial class Order {
		public int Id { get; set; }
		public string Customer { get; set; } = "";
		public string? Note { get; set; }
		public List<Item> Items { get; set; } = [];
	}

	[ToBon, FromBon]
	public partial class Item {
		public string Code { get; set; } = "";
		public int Price { get; set; }
	}
}
