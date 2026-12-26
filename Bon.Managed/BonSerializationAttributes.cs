using System;

namespace Bwerenzahca.Text.Bon;

/// <summary>
/// クラスに BON への書き出しメソッドを生成する（ソースジェネレーター用）。
/// 付けるクラスは partial でなければならない。
/// </summary>
/// <remarks>
/// 対象メンバーは <see cref="System.Runtime.Serialization.DataMemberAttribute"/> が付いたもの、
/// または <see cref="System.Runtime.Serialization.IgnoreDataMemberAttribute"/> が付いていない public なフィールド・プロパティ。
/// 派生クラスには引き継がれないため、派生クラスでも生成するならそのクラスにも付ける。
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class ToBonAttribute: Attribute {

	/// <summary>
	/// <see cref="ISerializableBon.SerializeBon(System.IO.Stream, bool)"/> を生成し、
	/// クラスに <see cref="ISerializableBon"/> を実装するなら true。既定は true
	/// </summary>
	public bool GenSerializeBon { get; set; } = true;

	/// <summary>
	/// <see cref="IToBon.ToBon(BonSchema?)"/> と <see cref="IToBon.MakeBonSchema"/> を生成し、
	/// クラスに <see cref="IToBon"/> を実装するなら true。既定は false
	/// </summary>
	public bool GenToBon { get; set; }

	/// <summary>
	/// <c>string ToBonString(bool withSchema)</c> を生成するなら true。既定は false
	/// </summary>
	public bool GenToBonString { get; set; }
}

/// <summary>
/// クラスに BON からの読み込みメソッドを生成し、<see cref="IFromBon{TSelf}"/> を実装する（ソースジェネレーター用）。
/// 付けるクラスは partial でなければならない。
/// </summary>
/// <remarks>
/// 派生クラスには引き継がれないため、派生クラスでも生成するならそのクラスにも付ける。
/// </remarks>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class FromBonAttribute: Attribute {
}
