#pragma once

// DLL 内部専用。公開インタフェースの実装クラスを定義する。DLL の利用者には配布しない。

#include "BonContainers.h"
#include <charconv>
#include <cmath>
#include <cstdint>
#include <iterator>
#include <limits>
#include <stdexcept>
#include <string>
#include <system_error>
#include <utility>

namespace Bwerenzahca::Text::Bon::Impl {

class BonInt final : public IBonInt {
public:
    explicit BonInt(std::int32_t value) noexcept : value_(value) {}

    std::int32_t Value() const noexcept override { return value_; }
    BonType GetBonType() const noexcept override { return BonType::Int; }
    bool ToBool() const override { return value_ != 0; }
    std::int32_t ToInt() const override { return value_; }
    std::int64_t ToLong() const override { return value_; }
    std::uint64_t ToULong() const override {
        if (value_ < 0) throw std::out_of_range("integer value is outside the UInt64 range");
        return static_cast<std::uint64_t>(value_);
    }
    double ToDouble() const override { return static_cast<double>(value_); }
    std::string ToStr() const override { return std::to_string(value_); }

private:
    std::int32_t value_;
};

class BonLong final : public IBonLong {
public:
    explicit BonLong(std::int64_t value) noexcept : value_(value) {}

    std::int64_t Value() const noexcept override { return value_; }
    BonType GetBonType() const noexcept override { return BonType::Int; }
    bool ToBool() const override { return value_ != 0; }
    std::int32_t ToInt() const override {
        if (value_ < (std::numeric_limits<std::int32_t>::min)()
            || value_ > (std::numeric_limits<std::int32_t>::max)()) {
            throw std::out_of_range("integer value is outside the Int32 range");
        }
        return static_cast<std::int32_t>(value_);
    }
    std::int64_t ToLong() const override { return value_; }
    std::uint64_t ToULong() const override {
        if (value_ < 0) throw std::out_of_range("integer value is outside the UInt64 range");
        return static_cast<std::uint64_t>(value_);
    }
    double ToDouble() const override { return static_cast<double>(value_); }
    std::string ToStr() const override { return std::to_string(value_); }

private:
    std::int64_t value_;
};

class BonULong final : public IBonULong {
public:
    explicit BonULong(std::uint64_t value) noexcept : value_(value) {}

    std::uint64_t Value() const noexcept override { return value_; }
    BonType GetBonType() const noexcept override { return BonType::UInt; }
    bool ToBool() const override { return value_ != 0; }
    std::int32_t ToInt() const override {
        if (value_ > static_cast<std::uint64_t>((std::numeric_limits<std::int32_t>::max)())) {
            throw std::out_of_range("integer value is outside the Int32 range");
        }
        return static_cast<std::int32_t>(value_);
    }
    std::int64_t ToLong() const override {
        if (value_ > static_cast<std::uint64_t>((std::numeric_limits<std::int64_t>::max)())) {
            throw std::out_of_range("integer value is outside the Int64 range");
        }
        return static_cast<std::int64_t>(value_);
    }
    std::uint64_t ToULong() const override { return value_; }
    double ToDouble() const override { return static_cast<double>(value_); }
    std::string ToStr() const override { return std::to_string(value_); }

private:
    std::uint64_t value_;
};

class BonBool final : public IBonBool {
public:
    explicit BonBool(bool value) noexcept : value_(value) {}

    bool Value() const noexcept override { return value_; }
    BonType GetBonType() const noexcept override { return BonType::Bool; }
    bool ToBool() const override { return value_; }
    std::int32_t ToInt() const override { return value_ ? 1 : 0; }
    std::int64_t ToLong() const override { return value_ ? 1 : 0; }
    std::uint64_t ToULong() const override { return value_ ? 1 : 0; }
    double ToDouble() const override { return value_ ? 1.0 : 0.0; }
    std::string ToStr() const override { return value_ ? "true" : "false"; }

private:
    bool value_;
};

class BonDouble final : public IBonDouble {
public:
    explicit BonDouble(double value) noexcept : value_(value) {}

    double Value() const noexcept override { return value_; }
    BonType GetBonType() const noexcept override { return BonType::Float; }
    bool ToBool() const override { return value_ != 0.0; }
    std::int32_t ToInt() const override { return CheckedInteger<std::int32_t>(); }
    std::int64_t ToLong() const override { return CheckedInteger<std::int64_t>(); }
    std::uint64_t ToULong() const override { return CheckedInteger<std::uint64_t>(); }
    double ToDouble() const override { return value_; }
    std::string ToStr() const override {
        char buffer[std::numeric_limits<double>::max_digits10 + 32];
        const auto result = std::to_chars(
            std::begin(buffer), std::end(buffer), value_, std::chars_format::general);
        if (result.ec != std::errc{}) {
            throw std::runtime_error("failed to format floating-point value");
        }
        return std::string(buffer, result.ptr);
    }

private:
    template <typename T>
    T CheckedInteger() const {
        if (!std::isfinite(value_)) {
            throw std::out_of_range("floating-point value is outside the integer range");
        }
        const double truncated = std::trunc(value_);
        const double minimum = static_cast<double>((std::numeric_limits<T>::min)());
        const double upperExclusive = static_cast<double>((std::numeric_limits<T>::max)())
            + 1.0;
        if (truncated < minimum || truncated >= upperExclusive) {
            throw std::out_of_range("floating-point value is outside the integer range");
        }
        return static_cast<T>(truncated);
    }

    double value_;
};

class BonString final : public IBonString {
public:
    explicit BonString(std::string value) : value_(std::move(value)) {}

    const std::string& Value() const noexcept override { return value_; }
    BonType GetBonType() const noexcept override { return BonType::String; }

    bool ToBool() const override {
        if (value_ == "true" || value_ == "t" || value_ == "\xE7\x9C\x9F") {
            return true;
        }
        if (value_ == "false" || value_ == "f" || value_ == "\xE5\x81\xBD") {
            return false;
        }
        throw std::invalid_argument("string cannot be converted to Boolean");
    }

    std::int32_t ToInt() const override {
        return ParseInteger<std::int32_t>();
    }

    std::int64_t ToLong() const override {
        return ParseInteger<std::int64_t>();
    }

    std::uint64_t ToULong() const override {
        ValidateNumberText(true);
        if (value_.front() == '-') {
            throw std::out_of_range("string value is outside the integer range");
        }
        return ParseInteger<std::uint64_t>();
    }

    double ToDouble() const override {
        ValidateNumberText(false);
        double result{};
        const auto parsed = std::from_chars(
            value_.data(), value_.data() + value_.size(), result, std::chars_format::fixed);
        if (parsed.ec == std::errc::result_out_of_range) {
            throw std::out_of_range("string value is outside the Double range");
        }
        if (parsed.ec != std::errc{} || parsed.ptr != value_.data() + value_.size()) {
            throw std::invalid_argument("string is not a valid number");
        }
        return result;
    }

    std::string ToStr() const override { return value_; }

private:
    template <typename T>
    T ParseInteger() const {
        ValidateNumberText(true);
        T result{};
        const auto parsed = std::from_chars(
            value_.data(), value_.data() + value_.size(), result, 10);
        if (parsed.ec == std::errc::result_out_of_range) {
            throw std::out_of_range("string value is outside the integer range");
        }
        if (parsed.ec != std::errc{} || parsed.ptr != value_.data() + value_.size()) {
            throw std::invalid_argument("string is not a valid number");
        }
        return result;
    }

    void ValidateNumberText(bool integer) const {
        if (value_.empty() || value_.front() == '+') {
            throw std::invalid_argument("string is not a valid number");
        }
        std::size_t offset = value_.front() == '-' ? 1 : 0;
        if (offset == value_.size()) {
            throw std::invalid_argument("string is not a valid number");
        }
        bool digitsBefore = false;
        bool digitsAfter = false;
        bool dot = false;
        for (; offset < value_.size(); ++offset) {
            const char c = value_[offset];
            if (c >= '0' && c <= '9') {
                if (dot) {
                    digitsAfter = true;
                } else {
                    digitsBefore = true;
                }
            } else if (!integer && c == '.' && !dot) {
                dot = true;
            } else {
                throw std::invalid_argument("string is not a valid number");
            }
        }
        if (integer ? !digitsBefore || dot : !digitsBefore && !digitsAfter) {
            throw std::invalid_argument("string is not a valid number");
        }
    }

    std::string value_;
};

// コンテナは検証済みの値を受け取る。公開の Make* 関数とパーサーが検証してから生成する。

class BonRecord final : public IBonRecord {
public:
    BonRecord(std::shared_ptr<const BonSchema> schema, std::vector<BonValuePtr> values)
        : schema_(std::move(schema)), values_(std::move(values)) {}

    BonType GetBonType() const noexcept override { return BonType::Record; }
    const std::shared_ptr<const BonSchema>& Schema() const noexcept override { return schema_; }
    std::size_t Count() const noexcept override { return values_.size(); }
    const BonValuePtr& At(std::size_t index) const override { return values_.at(index); }
    const BonValuePtr& At(const std::string& name) const override {
        const auto index = schema_->IndexOf(name);
        if (index == BonSchema::npos) throw std::out_of_range("field not found: \"" + name + "\"");
        return values_.at(index);
    }

private:
    std::shared_ptr<const BonSchema> schema_;
    std::vector<BonValuePtr> values_;
};

class BonRecordArray final : public IBonRecordArray {
public:
    BonRecordArray(std::shared_ptr<const BonSchema> schema, std::vector<std::shared_ptr<IBonRecord>> records)
        : schema_(std::move(schema)), records_(std::move(records)) {}

    BonType GetBonType() const noexcept override { return BonType::RecordArray; }
    const std::shared_ptr<const BonSchema>& Schema() const noexcept override { return schema_; }
    std::size_t Count() const noexcept override { return records_.size(); }
    const std::shared_ptr<IBonRecord>& At(std::size_t index) const override { return records_.at(index); }

private:
    std::shared_ptr<const BonSchema> schema_;
    std::vector<std::shared_ptr<IBonRecord>> records_;
};

class BonScalarArray final : public IBonScalarArray {
public:
    BonScalarArray(std::optional<BonScalarType> declared, std::optional<BonScalarType> inferred,
        std::vector<std::shared_ptr<IBonScalarValue>> values)
        : elementType_(declared), inferredType_(inferred), values_(std::move(values)) {}

    BonType GetBonType() const noexcept override { return BonType::ScalarArray; }
    std::optional<BonScalarType> ElementType() const noexcept override { return elementType_; }
    std::optional<BonScalarType> InferredType() const noexcept override { return inferredType_; }
    std::size_t Count() const noexcept override { return values_.size(); }
    const std::shared_ptr<IBonScalarValue>& At(std::size_t index) const override { return values_.at(index); }

private:
    std::optional<BonScalarType> elementType_;
    std::optional<BonScalarType> inferredType_;
    std::vector<std::shared_ptr<IBonScalarValue>> values_;
};

} // namespace Bwerenzahca::Text::Bon::Impl
