#pragma once

#include "BonExport.h"
#include <cstdint>
#include <memory>
#include <string>

namespace Bwerenzahca::Text::Bon {

enum class BonType {
    Bool,
    Int,
    UInt,
    Float,
    String,
    Record,
    RecordArray,
    ScalarArray,
};

/// BON の値の共通インタフェース。値は生成後に変更できない。
class IBonValue {
public:
    virtual ~IBonValue() = default;
    virtual BonType GetBonType() const noexcept = 0;

protected:
    IBonValue() = default;
    IBonValue(const IBonValue&) = default;
    IBonValue& operator=(const IBonValue&) = default;
};

/// スカラー値の変換操作
class IBonScalarValue : public IBonValue {
public:
    virtual bool ToBool() const = 0;
    virtual std::int32_t ToInt() const = 0;
    virtual std::int64_t ToLong() const = 0;
    virtual std::uint64_t ToULong() const = 0;
    virtual double ToDouble() const = 0;
    virtual std::string ToStr() const = 0;
};

/// 論理値
class IBonBool : public IBonScalarValue {
public:
    virtual bool Value() const noexcept = 0;
};

/// 32bit 整数値
class IBonInt : public IBonScalarValue {
public:
    virtual std::int32_t Value() const noexcept = 0;
};

/// 64bit 整数値。パーサーが読み取った整数はこの型になる。
class IBonLong : public IBonScalarValue {
public:
    virtual std::int64_t Value() const noexcept = 0;
};

/// 64bit 符号なし整数値。パーサーは型注釈 @U の位置の整数をこの型で読む。
class IBonULong : public IBonScalarValue {
public:
    virtual std::uint64_t Value() const noexcept = 0;
};

/// 倍精度浮動小数値
class IBonDouble : public IBonScalarValue {
public:
    virtual double Value() const noexcept = 0;
};

/// 文字列（UTF-8）
class IBonString : public IBonScalarValue {
public:
    virtual const std::string& Value() const noexcept = 0;
};

using BonValuePtr = std::shared_ptr<IBonValue>;

BON_API std::shared_ptr<IBonBool> MakeBonBool(bool value);
BON_API std::shared_ptr<IBonInt> MakeBonInt(std::int32_t value);
BON_API std::shared_ptr<IBonLong> MakeBonLong(std::int64_t value);
BON_API std::shared_ptr<IBonULong> MakeBonULong(std::uint64_t value);
BON_API std::shared_ptr<IBonDouble> MakeBonDouble(double value);
BON_API std::shared_ptr<IBonString> MakeBonString(std::string value);

} // namespace Bwerenzahca::Text::Bon
