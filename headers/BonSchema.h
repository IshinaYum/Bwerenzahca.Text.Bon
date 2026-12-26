#pragma once

#include "BonExport.h"
#include "BonValue.h"
#include <cstddef>
#include <functional>
#include <map>
#include <memory>
#include <optional>
#include <string>
#include <string_view>
#include <vector>

namespace Bwerenzahca::Text::Bon {

/// 型注釈で指定できる型（仕様 4.1）
enum class BonScalarType {
    Bool,   ///< 論理値（型コード B）
    Int,    ///< 整数（型コード I）。64ビット符号付き
    UInt,   ///< 符号なし整数（型コード U）。64ビット符号なし
    Float,  ///< 小数（型コード F）
    String, ///< 文字列（型コード S）
};

/// 型を型コード（B, I, U, F, S のいずれか）に変換する。未定義の値は std::invalid_argument
BON_API char ToTypeCode(BonScalarType type);

/// 型コードを型に変換する。型コードは大文字の B, I, U, F, S のみ。それ以外は std::nullopt
BON_API std::optional<BonScalarType> ParseTypeCode(char code) noexcept;

/// スカラー型を値の型に変換する
BON_API BonType ToBonType(BonScalarType type);

/// 値の型をスカラー型に変換する。スカラー型でなければ std::nullopt
BON_API std::optional<BonScalarType> ToBonScalarType(BonType type) noexcept;

/// フィールド定義の種類（仕様 4章）
enum class BonFieldKind {
    Untyped,     ///< 型注釈も入れ子スキーマもないフィールド（name）
    Scalar,      ///< 型注釈のあるフィールド（name@T）
    Record,      ///< レコードの入れ子スキーマを持つフィールド（name<...>）
    RecordArray, ///< レコード配列の入れ子スキーマを持つフィールド（name[...]）
    ScalarArray, ///< スカラー配列のフィールド（name[@T] または name[]）
};

class BonSchema;

/// スキーマのフィールド定義。不変オブジェクト。
/// 型注釈と入れ子スキーマの排他は、生成用の静的メンバー関数で保証する。
class BonField final {
public:
    /// 型注釈も入れ子スキーマもないフィールド name を作る
    BON_API static BonField Untyped(std::string name);
    /// 型注釈のあるフィールド name@T を作る
    BON_API static BonField Scalar(std::string name, BonScalarType type);
    /// レコードの入れ子スキーマを持つフィールド name<...> を作る。schema が nullptr なら std::invalid_argument
    BON_API static BonField Record(std::string name, std::shared_ptr<const BonSchema> schema);
    /// レコード配列の入れ子スキーマを持つフィールド name[...] を作る。schema が nullptr なら std::invalid_argument
    BON_API static BonField RecordArray(std::string name, std::shared_ptr<const BonSchema> schema);
    /// スカラー配列のフィールドを作る。要素の型を指定すれば name[@T]、std::nullopt なら name[] となる
    BON_API static BonField ScalarArray(std::string name, std::optional<BonScalarType> elementType = std::nullopt);

    /// フィールド名として正しいか調べる（仕様 3.5）。
    /// UTF-8 として正しく、1文字以上で、各文字が ASCII の -, 0-9, _, A-Z, a-z または U+0100 以降の文字であれば正しい
    BON_API static bool IsValidName(std::string_view name) noexcept;

    /// フィールド名
    const std::string& Name() const noexcept { return name_; }
    /// フィールド定義の種類
    BonFieldKind Kind() const noexcept { return kind_; }
    /// 型注釈。Scalar ではフィールドの型、ScalarArray では要素の型（name[] なら std::nullopt）。
    /// それ以外の種類では常に std::nullopt
    std::optional<BonScalarType> Type() const noexcept { return type_; }
    /// 入れ子スキーマ。Record ではレコードのスキーマ、RecordArray では要素のレコードのスキーマ。
    /// それ以外の種類では常に nullptr
    const std::shared_ptr<const BonSchema>& Schema() const noexcept { return schema_; }

    /// BON のフィールド定義の表記（name@I、name<a, b> など）を返す
    BON_API std::string ToString() const;
    BON_API std::size_t Hash() const noexcept;

private:
    BonField(std::string name, BonFieldKind kind, std::optional<BonScalarType> type,
        std::shared_ptr<const BonSchema> schema);
    friend class BonSchema;
    void AppendTo(std::string& out) const;

    std::string name_;
    BonFieldKind kind_;
    std::optional<BonScalarType> type_;
    std::shared_ptr<const BonSchema> schema_;
};

/// スキーマ（フィールド定義の並び）。不変オブジェクト。
/// フィールドが1つ以上あり、フィールド名が重複しないことを保証する。
class BonSchema final {
public:
    /// IndexOf でフィールドが見つからないときの値
    static constexpr std::size_t npos = static_cast<std::size_t>(-1);

    /// フィールド定義を並べてスキーマを作る。フィールドがない、またはフィールド名が重複していれば std::invalid_argument
    BON_API explicit BonSchema(std::vector<BonField> fields);

    /// フィールドの数
    std::size_t Count() const noexcept { return fields_.size(); }
    /// 位置でフィールド定義を取得する。範囲外は std::out_of_range
    const BonField& At(std::size_t index) const { return fields_.at(index); }
    /// 名前でフィールド定義を取得する。その名前のフィールドがなければ std::out_of_range
    BON_API const BonField& At(std::string_view name) const;
    /// フィールドの位置を返す。ない場合は npos
    BON_API std::size_t IndexOf(std::string_view name) const noexcept;
    /// その名前のフィールドがあれば true
    bool Contains(std::string_view name) const noexcept { return IndexOf(name) != npos; }
    /// 名前でフィールド定義を取得する。ない場合は nullptr
    const BonField* TryGetField(std::string_view name) const noexcept {
        const auto index = IndexOf(name);
        return index != npos ? &fields_[index] : nullptr;
    }

    const std::vector<BonField>& Fields() const noexcept { return fields_; }
    std::vector<BonField>::const_iterator begin() const noexcept { return fields_.begin(); }
    std::vector<BonField>::const_iterator end() const noexcept { return fields_.end(); }

    /// BON のスキーマの表記（<a@I, b[@S], c<x, y>> など）を返す
    BON_API std::string ToString() const;
    BON_API std::size_t Hash() const noexcept;

private:
    friend class BonField;
    void AppendTo(std::string& out, char open, char close) const;

    std::vector<BonField> fields_;
    std::map<std::string, std::size_t, std::less<>> indexByName_;
};

/// 名前・種類・型注釈・入れ子スキーマ（内容で比べる）がすべて等しければ true
BON_API bool operator==(const BonField& a, const BonField& b) noexcept;
/// フィールド定義が同じ順序ですべて等しければ true
BON_API bool operator==(const BonSchema& a, const BonSchema& b) noexcept;

/// フィールド定義を並べてスキーマを作り、レコードなどに渡せる共有ポインターで返す
inline std::shared_ptr<const BonSchema> MakeBonSchema(std::vector<BonField> fields) {
    return std::make_shared<const BonSchema>(std::move(fields));
}

} // namespace Bwerenzahca::Text::Bon

template <>
struct std::hash<Bwerenzahca::Text::Bon::BonField> {
    std::size_t operator()(const Bwerenzahca::Text::Bon::BonField& field) const noexcept { return field.Hash(); }
};

template <>
struct std::hash<Bwerenzahca::Text::Bon::BonSchema> {
    std::size_t operator()(const Bwerenzahca::Text::Bon::BonSchema& schema) const noexcept { return schema.Hash(); }
};
