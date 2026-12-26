using Bwerenzahca.Text.Bon;

namespace test.Managed;

public class ContainerTest {
	[Fact]
	public void RecordPadsMissingFieldsAndPreservesNullAndEmptyArray() {
		var schema = new BonSchema(BonField.Scalar("id", BonScalarType.Int), BonField.ScalarArray("tags", BonScalarType.String), BonField.Untyped("note"));
		var tags = new BonScalarArray(BonScalarType.String);
		var record = new BonRecord(schema, new BonLong(1), tags);
		Assert.Equal(3, record.Count);
		Assert.Same(tags, record["tags"]);
		Assert.Empty(tags);
		Assert.Null(record["note"]);
		Assert.Throws<ArgumentException>(() => new BonRecord(schema, new BonLong(1), tags, null, new BonString("extra")));
	}

	[Fact]
	public void RecordRejectsWrongDeclaredTypesAndNestedSchema() {
		var child = new BonSchema(BonField.Untyped("x"));
		var schema = new BonSchema(BonField.Scalar("id", BonScalarType.Int), BonField.Record("child", child));
		Assert.Throws<ArgumentException>(() => new BonRecord(schema, new BonString("1")));
		Assert.Throws<ArgumentException>(() => new BonRecord(schema, new BonInt(1), new BonRecord(new BonSchema(BonField.Untyped("y")))));
		Assert.IsAssignableFrom<IBonValue>(new BonRecord(schema));
	}

	[Fact]
	public void RecordArrayInfersUntypedFieldsAcrossRows() {
		var schema = new BonSchema(BonField.Untyped("v"));
		var rows = new BonRecordArray(schema, new BonRecord(schema), new BonRecord(schema, new BonInt(1)), new BonRecord(schema, new BonLong(2)));
		Assert.Equal(3, rows.Count);
		Assert.IsAssignableFrom<IBonValue>(rows);
		Assert.Throws<ArgumentException>(() => new BonRecordArray(schema, new BonRecord(schema, new BonInt(1)), new BonRecord(schema, new BonString("2"))));
		Assert.Throws<ArgumentException>(() => new BonRecordArray(schema, new BonRecord(new BonSchema(BonField.Untyped("other")))));
	}

	[Fact]
	public void ScalarArrayInfersAfterNullAndRejectsMismatch() {
		var values = new BonScalarArray(null, null, new BonInt(1), new BonLong(2), null);
		Assert.Equal(BonScalarType.Int, values.InferredType);
		Assert.Null(values.ElementType);
		Assert.Null(values[0]);
		Assert.IsAssignableFrom<IBonValue>(values);
		Assert.Throws<ArgumentException>(() => new BonScalarArray(null, new BonInt(1), new BonString("2")));
		Assert.Throws<ArgumentException>(() => new BonScalarArray(BonScalarType.Int, new BonString("1")));
	}

	[Fact]
	public void UnsignedIntegersRequireUIntAnnotation() {
		var schema = new BonSchema(BonField.Scalar("u", BonScalarType.UInt), BonField.Untyped("v"), BonField.ScalarArray("w"), BonField.ScalarArray("x", BonScalarType.UInt));
		var unsigned = new BonScalarArray(BonScalarType.UInt, new BonULong(1), null);
		Assert.Equal(BonScalarType.UInt, unsigned.InferredType);
		var record = new BonRecord(schema, new BonULong(1), new BonLong(2), unsigned, unsigned);
		Assert.Equal(4, record.Count);
		Assert.IsAssignableFrom<IBonValue>(new BonRecord(schema, null, unsigned));
		// 型注釈 U のない位置には符号なし整数を置けない（仕様 4.3）
		Assert.Throws<ArgumentException>(() => new BonRecord(schema, new BonLong(1)));
		Assert.Throws<ArgumentException>(() => new BonRecord(schema, null, new BonULong(1)));
		Assert.Throws<ArgumentException>(() => new BonScalarArray(null, new BonULong(1)));
		Assert.Throws<ArgumentException>(() => new BonScalarArray(BonScalarType.Int, new BonULong(1)));
		Assert.Throws<ArgumentException>(() => new BonScalarArray(BonScalarType.UInt, new BonLong(1)));
		Assert.Throws<ArgumentException>(() => new BonRecord(schema, null, null, null, new BonScalarArray(BonScalarType.Int, new BonLong(1))));
	}

	[Fact]
	public void ScalarConversionIsAvailableOnlyOnScalars() {
		IBonScalarValue value = new BonBool(true);
		Assert.True(value.ToBool());
		Assert.IsAssignableFrom<IBonValue>(value);
		IBonValue record = new BonRecord(new BonSchema(BonField.Untyped("x")));
		Assert.IsNotAssignableFrom<IBonScalarValue>(record);
	}
}
