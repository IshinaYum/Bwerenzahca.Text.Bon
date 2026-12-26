using Bwerenzahca.Text.Bon;

namespace Bon.UsageExample;

/// <summary>
/// クラスを定義せずに読む
/// </summary>
internal static partial class ValueExample {

	public static void Run() {
		var orders = (BonRecordArray)BonParser.Parse("""
			<id@I, customer@S, tags[@S]> [
			  {1, "Alice", [{"new"} {"gift"}]}
			  {2, , []}
			]
			""");

		foreach (var order in orders) {
			var id = ((IBonScalarValue)order["id"]!).ToInt();
			var customer = (order["customer"] as IBonScalarValue)?.ToStr() ?? "（空欄）";
			var tags = (BonScalarArray)order["tags"]!;
			Console.WriteLine($"{id}: {customer}, タグ {tags.Count} 件");
		}
	}
}
