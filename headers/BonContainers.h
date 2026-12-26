#pragma once

#include "BonSchema.h"
#include "BonValue.h"
#include <cstddef>
#include <memory>
#include <optional>
#include <stdexcept>
#include <string>
#include <vector>

namespace Bwerenzahca::Text::Bon {

/// スキーマ順に値を保持するレコード。nullptr は BON の空欄を表す。
class IBonRecord : public IBonValue {
public:
    virtual const std::shared_ptr<const BonSchema>& Schema() const noexcept = 0;
    /// フィールド数（スキーマのフィールド数と等しい）
    virtual std::size_t Count() const noexcept = 0;
    /// 位置で値を取得する。範囲外は std::out_of_range
    virtual const BonValuePtr& At(std::size_t index) const = 0;
    /// 名前で値を取得する。フィールドがなければ std::out_of_range
    virtual const BonValuePtr& At(const std::string& name) const = 0;
};

/// 同じスキーマに従うレコードの配列
class IBonRecordArray : public IBonValue {
public:
    virtual const std::shared_ptr<const BonSchema>& Schema() const noexcept = 0;
    virtual std::size_t Count() const noexcept = 0;
    /// 位置でレコードを取得する。範囲外は std::out_of_range
    virtual const std::shared_ptr<IBonRecord>& At(std::size_t index) const = 0;
};

/// スカラー値の配列。nullptr は空の要素を表す。
class IBonScalarArray : public IBonValue {
public:
    /// 明示された要素型。型注釈がなければ std::nullopt
    virtual std::optional<BonScalarType> ElementType() const noexcept = 0;
    /// 型注釈または値から決まった要素型。全要素が空なら std::nullopt
    virtual std::optional<BonScalarType> InferredType() const noexcept = 0;
    virtual std::size_t Count() const noexcept = 0;
    /// 位置で要素を取得する。範囲外は std::out_of_range
    virtual const std::shared_ptr<IBonScalarValue>& At(std::size_t index) const = 0;
};

/// レコードを作る。values がフィールド数より少なければ残りを空欄とする。
/// schema が nullptr、値の数が多すぎる、値がフィールド定義と一致しない場合は std::invalid_argument
BON_API std::shared_ptr<IBonRecord> MakeBonRecord(
    std::shared_ptr<const BonSchema> schema, std::vector<BonValuePtr> values);

/// レコード配列を作る。schema が nullptr、レコードが nullptr かスキーマが異なる、
/// 型注釈のないフィールドの値の型が行ごとに異なる場合は std::invalid_argument
BON_API std::shared_ptr<IBonRecordArray> MakeBonRecordArray(
    std::shared_ptr<const BonSchema> schema, std::vector<std::shared_ptr<IBonRecord>> records);

/// スカラー配列を作る。elementType がスカラー型でない、要素の型が一致しない場合は std::invalid_argument
BON_API std::shared_ptr<IBonScalarArray> MakeBonScalarArray(
    std::optional<BonScalarType> elementType, std::vector<std::shared_ptr<IBonScalarValue>> values);

} // namespace Bwerenzahca::Text::Bon
