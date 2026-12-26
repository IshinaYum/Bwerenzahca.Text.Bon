using Bwerenzahca.Text.Bon;
using Xunit;

namespace test.Managed;

public class ValueTest {

	[Theory]
	[InlineData(-2147483648, true, "-2147483648")]
	[InlineData(0, false, "0")]
	[InlineData(2147483647, true, "2147483647")]
	public void SetAndGetInt(int expected, bool boolExpected, string strExpected) {

		var v = new BonInt(expected);
		Assert.Equal(expected, v.Value);
		Assert.Equal(expected, v.ToInt());

		Assert.Equal((long)expected, v.ToLong());
		Assert.Equal((double)expected, v.ToDouble());
		Assert.Equal(boolExpected, v.ToBool());
		Assert.Equal(strExpected, v.ToStr());
	}


	[Theory]
	[InlineData(-2147483648L, true, "-2147483648", -2147483648)]
	[InlineData(0L, false, "0", 0)]
	[InlineData(2147483647L, true, "2147483647", 2147483647)]
	public void SetAndGetLong(long expected, bool boolExpected, string strExpected, int intExpected) {

		var v = new BonLong(expected);
		Assert.Equal(expected, v.Value);
		Assert.Equal(expected, v.ToLong());
		Assert.Equal((double)expected, v.ToDouble());

		Assert.Equal(intExpected, v.ToInt());
		Assert.Equal(boolExpected, v.ToBool());
		Assert.Equal(strExpected, v.ToStr());
	}


	[Theory]
	[InlineData(-2147483649L, true, "-2147483649")]
	[InlineData(2147483648L, true, "2147483648")]
	public void SetAndGetLongException(long expected, bool boolExpected, string strExpected) {
		var v = new BonLong(expected);
		Assert.Equal(expected, v.Value);
		Assert.Equal(expected, v.ToLong());
		Assert.Equal((double)expected, v.ToDouble());

		Assert.Throws<OverflowException>(() => v.ToInt());
		Assert.Equal(boolExpected, v.ToBool());
		Assert.Equal(strExpected, v.ToStr());
	}


	[Theory]
	[InlineData(0UL, false, "0")]
	[InlineData(2147483647UL, true, "2147483647")]
	public void SetAndGetULong(ulong expected, bool boolExpected, string strExpected) {
		var v = new BonULong(expected);
		Assert.Equal(BonType.UInt, v.BonType);
		Assert.Equal(expected, v.Value);
		Assert.Equal(expected, v.ToULong());
		Assert.Equal((long)expected, v.ToLong());
		Assert.Equal((int)expected, v.ToInt());
		Assert.Equal((double)expected, v.ToDouble());
		Assert.Equal(boolExpected, v.ToBool());
		Assert.Equal(strExpected, v.ToStr());
	}

	[Fact]
	public void ULongOverflow() {
		var max = new BonULong(ulong.MaxValue);
		Assert.Equal("18446744073709551615", max.ToStr());
		Assert.Equal(18446744073709551615.0, max.ToDouble());
		Assert.Throws<OverflowException>(() => max.ToLong());
		Assert.Throws<OverflowException>(() => max.ToInt());
		Assert.Equal(long.MaxValue, new BonULong(long.MaxValue).ToLong());
		Assert.Throws<OverflowException>(() => new BonULong(2147483648UL).ToInt());
	}

	[Fact]
	public void ToULongFromOtherScalars() {
		Assert.Equal(5UL, new BonInt(5).ToULong());
		Assert.Throws<OverflowException>(() => new BonInt(-1).ToULong());
		Assert.Equal((ulong)long.MaxValue, new BonLong(long.MaxValue).ToULong());
		Assert.Throws<OverflowException>(() => new BonLong(-1).ToULong());
		Assert.Equal(1UL, new BonBool(true).ToULong());
		Assert.Equal(0UL, new BonBool(false).ToULong());
		Assert.Equal(2UL, new BonDouble(2.9).ToULong());
		Assert.Equal(0UL, new BonDouble(-0.5).ToULong());
		Assert.Throws<OverflowException>(() => new BonDouble(-1.0).ToULong());
		Assert.Throws<OverflowException>(() => new BonDouble(18446744073709551616.0).ToULong());
		Assert.Throws<OverflowException>(() => new BonDouble(double.NaN).ToULong());
		Assert.Equal(ulong.MaxValue, new BonString("18446744073709551615").ToULong());
		Assert.Throws<OverflowException>(() => new BonString("18446744073709551616").ToULong());
		Assert.Throws<OverflowException>(() => new BonString("-1").ToULong());
		Assert.Throws<OverflowException>(() => new BonString("-0").ToULong());
		Assert.Throws<FormatException>(() => new BonString("+1").ToULong());
		Assert.Throws<FormatException>(() => new BonString("1.0").ToULong());
		Assert.Throws<FormatException>(() => new BonString("-x").ToULong());
	}


	[Theory]
	[InlineData(true, 1, "true")]
	[InlineData(false, 0, "false")]
	public void SetAndGetBool(bool expected, int intExpected, string strExpected) {

		var v = new BonBool(expected);
		Assert.Equal(expected, v.Value);
		Assert.Equal(expected, v.ToBool());

		Assert.Equal(intExpected, v.ToInt());
		Assert.Equal((long)intExpected, v.ToLong());
		Assert.Equal((double)intExpected, v.ToDouble());
		Assert.Equal(strExpected, v.ToStr());
	}

	[Theory]
	[InlineData(3.75, true, 3, "3.75")]
	[InlineData(-3.75, true, -3, "-3.75")]
	[InlineData(0.0, false, 0, "0")]
	[InlineData(0.5, true, 0, "0.5")]
	public void SetAndGetDouble(double expected, bool boolExpected, int intExpected, string strExpected) {

		var v = new BonDouble(expected);
		Assert.Equal(expected, v.Value);
		Assert.Equal(expected, v.ToDouble());

		Assert.Equal(boolExpected, v.ToBool());
		Assert.Equal(intExpected, v.ToInt());
		Assert.Equal((long)intExpected, v.ToLong());
		Assert.Equal(strExpected, v.ToStr());
	}


	[Fact]
	public void DoubleNegativeZero() {
		var v = new BonDouble(-0.0);
		Assert.True(double.IsNegative(v.ToDouble()));
		Assert.False(v.ToBool());
		Assert.Equal(0, v.ToInt());
	}


	[Theory]
	[InlineData(2147483648.0)]
	[InlineData(-2147483649.0)]
	[InlineData(1e19)]
	[InlineData(double.NaN)]
	[InlineData(double.PositiveInfinity)]
	public void DoubleToIntOverflow(double value) {
		var v = new BonDouble(value);
		Assert.Throws<OverflowException>(() => v.ToInt());
		if (value is >= -9223372036854775808.0 and < 9223372036854775808.0) {
			Assert.Equal((long)value, v.ToLong());
		} else {
			Assert.Throws<OverflowException>(() => v.ToLong());
		}
	}


	[Theory]
	[InlineData("123", 123, 123L, 123.0)]
	[InlineData("-5", -5, -5L, -5.0)]
	[InlineData("0", 0, 0L, 0.0)]
	public void StringToNumber(string s, int intExpected, long longExpected, double doubleExpected) {
		var v = new BonString(s);
		Assert.Equal(s, v.Value);
		Assert.Equal(s, v.ToStr());
		Assert.Equal(intExpected, v.ToInt());
		Assert.Equal(longExpected, v.ToLong());
		Assert.Equal(doubleExpected, v.ToDouble());
	}


	[Theory]
	[InlineData("3.14", 3.14)]
	[InlineData("-0.5", -0.5)]
	[InlineData("1.", 1.0)]
	[InlineData(".5", 0.5)]
	public void StringToDouble(string s, double expected) {
		var v = new BonString(s);
		Assert.Equal(expected, v.ToDouble());
		Assert.Throws<FormatException>(() => v.ToInt());
	}


	[Theory]
	[InlineData("true", true)]
	[InlineData("t", true)]
	[InlineData("真", true)]
	[InlineData("false", false)]
	[InlineData("f", false)]
	[InlineData("偽", false)]
	public void StringToBool(string s, bool expected) {
		Assert.Equal(expected, new BonString(s).ToBool());
	}


	[Theory]
	[InlineData("")]
	[InlineData("TRUE")]
	[InlineData("1")]
	[InlineData(" t")]
	public void StringToBoolInvalid(string s) {
		Assert.Throws<FormatException>(() => new BonString(s).ToBool());
	}


	[Theory]
	[InlineData("")]
	[InlineData("abc")]
	[InlineData("+5")]
	[InlineData("+5.0")]
	[InlineData(".")]
	[InlineData(" 5")]
	[InlineData("1e3")]
	[InlineData("1,000")]
	public void StringToNumberInvalid(string s) {
		var v = new BonString(s);
		Assert.Throws<FormatException>(() => v.ToInt());
		Assert.Throws<FormatException>(() => v.ToLong());
		Assert.Throws<FormatException>(() => v.ToDouble());
	}


	[Fact]
	public void StringToIntOverflow() {
		var v = new BonString("9223372036854775807");
		Assert.Throws<OverflowException>(() => v.ToInt());
		Assert.Equal(long.MaxValue, v.ToLong());
		Assert.Throws<OverflowException>(() => new BonString("9223372036854775808").ToLong());
	}


	[Fact]
	public void StringEmptyAndNull() {
		var v = new BonString("");
		Assert.Equal("", v.ToStr());
		Assert.Throws<ArgumentNullException>(() => new BonString(null!));
	}
}
