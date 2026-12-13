using System.Text.Json;
using Bwerenzahca.Text.Bon;

if (args.Length > 1) {
	throw new ArgumentException("Usage: Bon.JsonExample [input.bon]");
}

var inputPath = args.Length == 1
	? args[0]
	: Path.Combine(AppContext.BaseDirectory, "data", "001.bon");
var value = BonParser.ParseFile(inputPath);
using var writer = new Utf8JsonWriter(Console.OpenStandardOutput(), new JsonWriterOptions { Indented = true });
WriteValue(writer, value);
writer.Flush();
Console.WriteLine();

static void WriteValue(Utf8JsonWriter writer, IBonValue? value) {
	switch (value) {
	case null:
		writer.WriteNullValue();
		break;
	case BonRecord record:
		writer.WriteStartObject();
		for (var i = 0; i < record.Count; i++) {
			writer.WritePropertyName(record.Schema[i].Name);
			WriteValue(writer, record[i]);
		}
		writer.WriteEndObject();
		break;
	case BonRecordArray records:
		writer.WriteStartArray();
		foreach (var record in records) {
			WriteValue(writer, record);
		}
		writer.WriteEndArray();
		break;
	case BonScalarArray scalars:
		writer.WriteStartArray();
		foreach (var scalar in scalars) {
			WriteValue(writer, scalar);
		}
		writer.WriteEndArray();
		break;
	case IBonScalarValue scalar:
		switch (scalar.BonType) {
		case BonType.Bool:
			writer.WriteBooleanValue(scalar.ToBool());
			break;
		case BonType.Int:
			writer.WriteNumberValue(scalar.ToLong());
			break;
		case BonType.UInt:
			writer.WriteNumberValue(scalar.ToULong());
			break;
		case BonType.Float:
			writer.WriteNumberValue(scalar.ToDouble());
			break;
		case BonType.String:
			writer.WriteStringValue(scalar.ToStr());
			break;
		default:
			throw new NotSupportedException($"Unsupported BON scalar type: {scalar.BonType}");
		}
		break;
	default:
		throw new NotSupportedException($"Unsupported BON value type: {value.BonType}");
	}
}
