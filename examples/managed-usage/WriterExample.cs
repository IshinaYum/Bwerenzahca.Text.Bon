using Bwerenzahca.Text.Bon;

namespace Bon.UsageExample;

/// <summary>
/// 値を組み立てて書き出す
/// </summary>
internal static partial class WriterExample {

	public static void Run() {
		var schema = new BonSchema(
			BonField.Scalar("name", BonScalarType.String),
			BonField.Scalar("age", BonScalarType.Int));

		var people = new BonRecordArray(schema,
			new BonRecord(schema, new BonString("Alice"), new BonInt(30)),
			new BonRecord(schema, new BonString("Bob"), null));  // null は空欄になる

		Console.WriteLine(BonWriter.Write(people, new BonWriterOptions { Indented = true }));
	}
}
