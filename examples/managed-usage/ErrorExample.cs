using Bwerenzahca.Text.Bon;

namespace Bon.UsageExample;

/// <summary>
/// エラーを処理する
/// </summary>
internal static partial class ErrorExample {

	public static void Run() {
		try {
			BonParser.Parse("""<id@I>{"1"}""");
		} catch (BonFormatException e) {
			Console.WriteLine($"{e.Code} {e.Line} 行 {e.Column} 列");  // BON022 1 行 8 列
		}
	}
}
