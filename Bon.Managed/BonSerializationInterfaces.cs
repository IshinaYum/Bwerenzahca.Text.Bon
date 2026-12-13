using System;
using System.IO;

namespace Bwerenzahca.Text.Bon;

/// <summary>
/// BON テキストとしてストリームに書き出せるオブジェクト。
/// <see cref="ToBonAttribute"/>（<see cref="ToBonAttribute.GenSerializeBon"/> = true）で生成される
/// </summary>
public interface ISerializableBon {

	/// <summary>
	/// オブジェクトを BON テキストとして UTF-8（BOM なし）でストリームに直接書く。ストリームは閉じない
	/// </summary>
	/// <param name="outStream">書き出し先</param>
	/// <param name="withSchema">
	/// true ならスキーマも書く。false ならスキーマは書かない（親ですでに書き出されている場合）
	/// </param>
	/// <param name="options">書き出しの設定。null なら既定（整形なし・事前検査なし）</param>
	/// <exception cref="ArgumentException">書き出せない値を含む、またはオプションの値が不正</exception>
	void SerializeBon(Stream outStream, bool withSchema, BonWriterOptions? options = null);
}

/// <summary>
/// BON のレコードに変換できるオブジェクト。
/// <see cref="ToBonAttribute"/>（<see cref="ToBonAttribute.GenToBon"/> = true）で生成される
/// </summary>
public interface IToBon {

	/// <summary>
	/// オブジェクトを BON のレコードに変換する
	/// </summary>
	/// <param name="schema">
	/// レコードのスキーマ。null なら <see cref="MakeBonSchema"/> で作る。
	/// 同じ型のレコードを並べるときに、作ったスキーマを共有するために渡す
	/// </param>
	BonRecord ToBon(BonSchema? schema);

	/// <summary>
	/// この型の BON スキーマを作る
	/// </summary>
	BonSchema MakeBonSchema();
}

/// <summary>
/// BON の値から作れるオブジェクト。
/// <see cref="FromBonAttribute"/> で生成される
/// </summary>
/// <typeparam name="TSelf">実装する型自身</typeparam>
public interface IFromBon<TSelf> where TSelf: IFromBon<TSelf> {

	/// <summary>
	/// BON の値からオブジェクトを作る
	/// </summary>
	/// <param name="value">読み込む値</param>
	/// <exception cref="ArgumentNullException">null 不可のメンバーに null が読み込まれる</exception>
	static abstract TSelf FromBon(IBonValue value);
}
