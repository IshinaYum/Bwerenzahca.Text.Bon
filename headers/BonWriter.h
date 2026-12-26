#pragma once

#include "BonContainers.h"
#include "BonExport.h"
#include <ostream>
#include <string>

namespace Bwerenzahca::Text::Bon {

/// BON テキストの書き出し設定
struct BonWriterOptions {
    /// 改行とインデントを入れて整形するなら true。false なら空白を入れずに1行で書く
    bool indented = false;
    /// 整形時の1段分のインデント。空白文字（U+0001～U+0020）だけからなる文字列
    std::string indentText = "\t";
    /// 整形時の改行コード。"\n" または "\r\n"
    std::string newLine = "\n";
};

/// BON テキストを書き出す。
/// トップレベルの値は IBonRecord または IBonRecordArray でなければならない（仕様 2章）。
///
/// - スキーマは親のスキーマで定義済みなら値側に書かない（6.3）。型注釈のないフィールドでは値の直前に書く（6.1）
/// - 論理値は t / f、小数は指数表記を使わず必ず小数点を含めて書く（24.0、-0.0）
/// - レコード末尾の空欄は , ごと省略する。コメントは書かない
/// - 書き出せない値（NaN・無限大、U+0000 や UTF-8 として正しくない文字列、定義と一致しない値など）や
///   不正な設定は std::invalid_argument。その場合は何も書き出さない
class BON_API BonWriter final {
public:
    /// 値を UTF-8 の BON テキストに変換する
    static std::string Write(const IBonValue& value, const BonWriterOptions& options = {});
    /// 値を BON テキストとしてストリームに書く（BOM なし）
    static void Write(std::ostream& stream, const IBonValue& value, const BonWriterOptions& options = {});
    /// 値を BON テキストとして UTF-8（BOM なし）のファイルに書く。既存のファイルは上書きする。
    /// 開けなければ std::ios_base::failure
    static void WriteFile(const std::string& path, const IBonValue& value, const BonWriterOptions& options = {});
};

} // namespace Bwerenzahca::Text::Bon
