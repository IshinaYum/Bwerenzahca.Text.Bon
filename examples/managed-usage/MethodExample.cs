using Bwerenzahca.Text.Bon;

namespace Bon.UsageExample;

/// <summary>
/// 生成するメソッドを選ぶ
/// </summary>
internal static partial class MethodExample {

	public static void Run() {
		var point = new Point { X = 1, Y = 2 };
		Console.WriteLine(point.ToBonString(withSchema: true));  // <X@I,Y@I>{1,2}
	}

	[ToBon(GenToBonString = true)]
	public partial class Point {
		public int X { get; set; }
		public int Y { get; set; }
	}
}
