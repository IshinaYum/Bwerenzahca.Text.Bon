using Bwerenzahca.Text.Bon;

namespace Bon.UsageExample;

/// <summary>
/// 配列のファイルを1件ずつオブジェクトに変換する
/// </summary>
internal static partial class ArrayExample {

	public static void Run() {
		var value = BonParser.Parse("""<Name@S, Age@I> [ {"Alice", 30} {"Bob", 25} ]""");
		List<Person> people = ((BonRecordArray)value).Select(Person.FromBon).ToList();
		Console.WriteLine(people.Count);
	}

	[FromBon]
	public partial class Person {
		public string Name { get; set; } = "";
		public int Age { get; set; }
	}
}
