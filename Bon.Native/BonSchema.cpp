#include "pch.h"
#include "BonSchema.h"
#include <stdexcept>

namespace Bwerenzahca::Text::Bon {

namespace {

bool IsDefined(BonScalarType type) noexcept {
    switch (type) {
    case BonScalarType::Bool:
    case BonScalarType::Int:
    case BonScalarType::UInt:
    case BonScalarType::Float:
    case BonScalarType::String:
        return true;
    }
    return false;
}

BonScalarType CheckType(BonScalarType type) {
    if (!IsDefined(type)) throw std::invalid_argument("undefined scalar type");
    return type;
}

bool IsAsciiNameChar(unsigned char c) noexcept {
    return c == '-' || c == '_' || (c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
}

void CombineHash(std::size_t& seed, std::size_t value) noexcept {
    seed ^= value + 0x9e3779b97f4a7c15ull + (seed << 6) + (seed >> 2);
}

} // namespace

char ToTypeCode(BonScalarType type) {
    switch (type) {
    case BonScalarType::Bool: return 'B';
    case BonScalarType::Int: return 'I';
    case BonScalarType::UInt: return 'U';
    case BonScalarType::Float: return 'F';
    case BonScalarType::String: return 'S';
    }
    throw std::invalid_argument("undefined scalar type");
}

std::optional<BonScalarType> ParseTypeCode(char code) noexcept {
    switch (code) {
    case 'B': return BonScalarType::Bool;
    case 'I': return BonScalarType::Int;
    case 'U': return BonScalarType::UInt;
    case 'F': return BonScalarType::Float;
    case 'S': return BonScalarType::String;
    default: return std::nullopt;
    }
}

BonType ToBonType(BonScalarType type) {
    switch (type) {
    case BonScalarType::Bool: return BonType::Bool;
    case BonScalarType::Int: return BonType::Int;
    case BonScalarType::UInt: return BonType::UInt;
    case BonScalarType::Float: return BonType::Float;
    case BonScalarType::String: return BonType::String;
    }
    throw std::invalid_argument("undefined scalar type");
}

std::optional<BonScalarType> ToBonScalarType(BonType type) noexcept {
    switch (type) {
    case BonType::Bool: return BonScalarType::Bool;
    case BonType::Int: return BonScalarType::Int;
    case BonType::UInt: return BonScalarType::UInt;
    case BonType::Float: return BonScalarType::Float;
    case BonType::String: return BonScalarType::String;
    default: return std::nullopt;
    }
}

// BonField

BonField::BonField(std::string name, BonFieldKind kind, std::optional<BonScalarType> type,
    std::shared_ptr<const BonSchema> schema)
    : name_(std::move(name)), kind_(kind), type_(type), schema_(std::move(schema)) {
    if (!IsValidName(name_)) throw std::invalid_argument("invalid field name: \"" + name_ + "\"");
}

BonField BonField::Untyped(std::string name) {
    return BonField(std::move(name), BonFieldKind::Untyped, std::nullopt, nullptr);
}

BonField BonField::Scalar(std::string name, BonScalarType type) {
    return BonField(std::move(name), BonFieldKind::Scalar, CheckType(type), nullptr);
}

BonField BonField::Record(std::string name, std::shared_ptr<const BonSchema> schema) {
    if (!schema) throw std::invalid_argument("schema is null");
    return BonField(std::move(name), BonFieldKind::Record, std::nullopt, std::move(schema));
}

BonField BonField::RecordArray(std::string name, std::shared_ptr<const BonSchema> schema) {
    if (!schema) throw std::invalid_argument("schema is null");
    return BonField(std::move(name), BonFieldKind::RecordArray, std::nullopt, std::move(schema));
}

BonField BonField::ScalarArray(std::string name, std::optional<BonScalarType> elementType) {
    if (elementType) CheckType(*elementType);
    return BonField(std::move(name), BonFieldKind::ScalarArray, elementType, nullptr);
}

bool BonField::IsValidName(std::string_view name) noexcept {
    if (name.empty()) return false;
    for (std::size_t i = 0; i < name.size();) {
        const auto c = static_cast<unsigned char>(name[i]);
        if (c < 0x80) {
            if (!IsAsciiNameChar(c)) return false;
            ++i;
            continue;
        }
        // UTF-8 として正しい 2〜4 バイトの並びのうち、U+0100 以降の文字だけを受け付ける
        std::size_t length;
        char32_t code;
        if (c >= 0xC2 && c <= 0xDF) { length = 2; code = c & 0x1F; }
        else if (c >= 0xE0 && c <= 0xEF) { length = 3; code = c & 0x0F; }
        else if (c >= 0xF0 && c <= 0xF4) { length = 4; code = c & 0x07; }
        else return false;
        if (i + length > name.size()) return false;
        for (std::size_t j = 1; j < length; ++j) {
            const auto next = static_cast<unsigned char>(name[i + j]);
            if ((next & 0xC0) != 0x80) return false;
            code = (code << 6) | (next & 0x3F);
        }
        const bool overlong = (length == 3 && code < 0x800) || (length == 4 && code < 0x10000);
        const bool surrogate = code >= 0xD800 && code <= 0xDFFF;
        if (overlong || surrogate || code > 0x10FFFF || code < 0x100) return false;
        i += length;
    }
    return true;
}

void BonField::AppendTo(std::string& out) const {
    out += name_;
    switch (kind_) {
    case BonFieldKind::Scalar:
        out += '@';
        out += ToTypeCode(*type_);
        break;
    case BonFieldKind::Record:
        schema_->AppendTo(out, '<', '>');
        break;
    case BonFieldKind::RecordArray:
        schema_->AppendTo(out, '[', ']');
        break;
    case BonFieldKind::ScalarArray:
        out += '[';
        if (type_) {
            out += '@';
            out += ToTypeCode(*type_);
        }
        out += ']';
        break;
    default:
        break;
    }
}

std::string BonField::ToString() const {
    std::string out;
    AppendTo(out);
    return out;
}

std::size_t BonField::Hash() const noexcept {
    std::size_t seed = std::hash<std::string>{}(name_);
    CombineHash(seed, static_cast<std::size_t>(kind_));
    CombineHash(seed, type_ ? static_cast<std::size_t>(*type_) + 1 : 0);
    CombineHash(seed, schema_ ? schema_->Hash() : 0);
    return seed;
}

bool operator==(const BonField& a, const BonField& b) noexcept {
    if (&a == &b) return true;
    if (a.Name() != b.Name() || a.Kind() != b.Kind() || a.Type() != b.Type()) return false;
    const auto& x = a.Schema();
    const auto& y = b.Schema();
    if (x == y) return true;
    return x && y && *x == *y;
}

// BonSchema

BonSchema::BonSchema(std::vector<BonField> fields) : fields_(std::move(fields)) {
    if (fields_.empty()) throw std::invalid_argument("schema must have at least one field");
    for (std::size_t i = 0; i < fields_.size(); ++i) {
        if (!indexByName_.emplace(fields_[i].Name(), i).second) {
            throw std::invalid_argument("duplicate field name: \"" + fields_[i].Name() + "\"");
        }
    }
}

const BonField& BonSchema::At(std::string_view name) const {
    const auto index = IndexOf(name);
    if (index == npos) throw std::out_of_range("field not found: \"" + std::string(name) + "\"");
    return fields_[index];
}

std::size_t BonSchema::IndexOf(std::string_view name) const noexcept {
    const auto it = indexByName_.find(name);
    return it != indexByName_.end() ? it->second : npos;
}

void BonSchema::AppendTo(std::string& out, char open, char close) const {
    out += open;
    for (std::size_t i = 0; i < fields_.size(); ++i) {
        if (i > 0) out += ", ";
        fields_[i].AppendTo(out);
    }
    out += close;
}

std::string BonSchema::ToString() const {
    std::string out;
    AppendTo(out, '<', '>');
    return out;
}

std::size_t BonSchema::Hash() const noexcept {
    std::size_t seed = fields_.size();
    for (const auto& field : fields_) CombineHash(seed, field.Hash());
    return seed;
}

bool operator==(const BonSchema& a, const BonSchema& b) noexcept {
    return &a == &b || a.Fields() == b.Fields();
}

} // namespace Bwerenzahca::Text::Bon
