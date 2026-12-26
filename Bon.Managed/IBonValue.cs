using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Bwerenzahca.Text.Bon;

public enum BonType {
	Bool,
	Int,
	UInt,
	Float,
	String,
	Record,
	RecordArray,
	ScalarArray
}

/// <summary>
/// BON の値の共通インタフェース
/// </summary>
public interface IBonValue {

	/// <summary>
	/// Gets the type of this BON value.
	/// </summary>
	public BonType BonType { get; }
}

/// <summary>
/// スカラー値の変換操作
/// </summary>
public interface IBonScalarValue: IBonValue {

	/// <summary>
	/// 真偽値として取得
	/// </summary>
	/// <returns>真偽値に変換して返す</returns>
	public bool ToBool();

	/// <summary>
	/// 32bit整数値として取得
	/// </summary>
	/// <returns>32bit整数値に変換して返す</returns>
	public int ToInt();

	/// <summary>
	/// 64bit整数値として取得
	/// </summary>
	/// <returns>64bit整数値に変換して返す</returns>
	public long ToLong();

	/// <summary>
	/// 64bit符号なし整数値として取得
	/// </summary>
	/// <returns>64bit符号なし整数値に変換して返す</returns>
	public ulong ToULong();

	/// <summary>
	/// 倍精度浮動小数値として取得
	/// </summary>
	/// <returns>倍精度浮動小数値に変換して返す</returns>
	public double ToDouble();

	/// <summary>
	/// 文字列として取得
	/// </summary>
	/// <returns>文字列に変換して返す</returns>
	public string ToStr();
}


/// <summary>
/// 整数値
/// </summary>
/// <param name="v">所持する整数値</param>
public sealed class BonInt(int v): IBonScalarValue {

	/// <summary>
	/// 値を取得できる
	/// </summary>
	public int Value { get; } = v;

	public BonType BonType { get=> BonType.Int; }

	public bool ToBool() {
		return Value != 0;
	}

	public int ToInt() {
		return Value;
	}

	public long ToLong() {
		return Value;
	}

	/// <remarks>負数の場合は <see cref="OverflowException"/></remarks>
	public ulong ToULong() {
		return checked((ulong)Value);
	}

	public double ToDouble() {
		return Value;
	}

	public string ToStr() {
		return Value.ToString();
	}
}

/// <summary>
/// 整数値
/// </summary>
/// <param name="v">所持する整数値</param>
public sealed class BonLong(long v): IBonScalarValue {

	/// <summary>
	/// 値を取得できる
	/// </summary>
	public long Value { get; } = v;

	public BonType BonType { get => BonType.Int; }

	public bool ToBool() {
		return Value != 0;
	}

	public int ToInt() {
		return checked((int)Value);
	}

	public long ToLong() {
		return Value;
	}

	/// <remarks>負数の場合は <see cref="OverflowException"/></remarks>
	public ulong ToULong() {
		return checked((ulong)Value);
	}

	public double ToDouble() {
		return Value;
	}

	public string ToStr() {
		return Value.ToString();
	}
}

/// <summary>
/// 64bit符号なし整数値（型注釈 U）
/// </summary>
/// <param name="v">所持する整数値</param>
public sealed class BonULong(ulong v): IBonScalarValue {

	/// <summary>
	/// 値を取得できる
	/// </summary>
	public ulong Value { get; } = v;

	public BonType BonType { get => BonType.UInt; }

	public bool ToBool() {
		return Value != 0;
	}

	/// <remarks>範囲外の場合は <see cref="OverflowException"/></remarks>
	public int ToInt() {
		return checked((int)Value);
	}

	/// <remarks>範囲外の場合は <see cref="OverflowException"/></remarks>
	public long ToLong() {
		return checked((long)Value);
	}

	public ulong ToULong() {
		return Value;
	}

	public double ToDouble() {
		return Value;
	}

	public string ToStr() {
		return Value.ToString(CultureInfo.InvariantCulture);
	}
}

/// <summary>
/// 真偽値
/// </summary>
/// <param name="v">所持する真偽値</param>
public sealed class BonBool(bool v): IBonScalarValue {

	/// <summary>
	/// 値を取得できる
	/// </summary>
	public bool Value { get; } = v;

	public BonType BonType { get => BonType.Bool; }

	public bool ToBool() {
		return Value;
	}

	public int ToInt() {
		return Value ? 1 : 0;
	}

	public long ToLong() {
		return Value ? 1L : 0L;
	}

	public ulong ToULong() {
		return Value ? 1UL : 0UL;
	}

	public double ToDouble() {
		return Value ? 1.0 : 0.0;
	}

	public string ToStr() {
		return Value ? "true" : "false";
	}
}

/// <summary>
/// 倍精度浮動小数値
/// </summary>
/// <param name="v">所持する倍精度浮動小数値</param>
public sealed class BonDouble(double v): IBonScalarValue {

	/// <summary>
	/// 値を取得できる
	/// </summary>
	public double Value { get; } = v;

	public BonType BonType { get => BonType.Float; }

	public bool ToBool() {
		return Value != 0.0;
	}

	/// <remarks>小数部は切り捨てる。範囲外または NaN の場合は <see cref="OverflowException"/></remarks>
	public int ToInt() {
		return checked((int)Value);
	}

	/// <remarks>小数部は切り捨てる。範囲外または NaN の場合は <see cref="OverflowException"/></remarks>
	public long ToLong() {
		return checked((long)Value);
	}

	/// <remarks>小数部は切り捨てる。範囲外または NaN の場合は <see cref="OverflowException"/></remarks>
	public ulong ToULong() {
		return checked((ulong)Value);
	}

	public double ToDouble() {
		return Value;
	}

	public string ToStr() {
		return Value.ToString(CultureInfo.InvariantCulture);
	}
}

/// <summary>
/// 文字列
/// </summary>
/// <param name="v">所持する文字列</param>
public sealed class BonString(string v): IBonScalarValue {

	/// <summary>
	/// 値を取得できる
	/// </summary>
	public string Value { get; } = v ?? throw new ArgumentNullException(nameof(v));

	public BonType BonType { get => BonType.String; }

	/// <remarks>論理値リテラル（true / t / 真、false / f / 偽）のみ受け付ける。それ以外は <see cref="FormatException"/></remarks>
	public bool ToBool() {
		return Value switch {
			"true" or "t" or "真" => true,
			"false" or "f" or "偽" => false,
			_ => throw new FormatException($"論理値に変換できない文字列です: \"{Value}\""),
		};
	}

	/// <remarks>書式が不正なら <see cref="FormatException"/>、範囲外なら <see cref="OverflowException"/></remarks>
	public int ToInt() {
		return int.Parse(NumberText(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
	}

	/// <remarks>書式が不正なら <see cref="FormatException"/>、範囲外なら <see cref="OverflowException"/></remarks>
	public long ToLong() {
		return long.Parse(NumberText(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
	}

	/// <remarks>書式が不正なら <see cref="FormatException"/>、負数を含む範囲外なら <see cref="OverflowException"/></remarks>
	public ulong ToULong() {
		var text = NumberText();
		if (text.StartsWith('-')) {
			// 書式が正しければ負数（-0 を含む）として範囲外とする
			long.Parse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
			throw new OverflowException($"符号なし整数の範囲外です: \"{Value}\"");
		}
		return ulong.Parse(text, NumberStyles.None, CultureInfo.InvariantCulture);
	}

	/// <remarks>書式が不正なら <see cref="FormatException"/></remarks>
	public double ToDouble() {
		return double.Parse(NumberText(), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
	}

	/// <summary>
	/// 数値として解釈する文字列を返す。正符号 <c>+</c> は仕様上の数値表記にないため不正とする
	/// </summary>
	private string NumberText() {
		if (Value.StartsWith('+')) {
			throw new FormatException($"数値に変換できない文字列です: \"{Value}\"");
		}
		return Value;
	}

	public string ToStr() {
		return Value;
	}
}
