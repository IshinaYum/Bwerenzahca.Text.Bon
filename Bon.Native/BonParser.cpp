#include "pch.h"
#include "BonParser.h"
#include "BonValueImpl.h"
#include <fstream>
#include <iterator>
#include <unordered_set>
#include <cstdlib>
#include <cerrno>
#include <cctype>

namespace Bwerenzahca::Text::Bon {

BonFormatException::BonFormatException(std::string c, std::size_t p, std::size_t l, std::size_t col)
    : std::runtime_error(c + " at line " + std::to_string(l) + ", column " + std::to_string(col)),
      code(std::move(c)), position(p), line(l), column(col) {}

namespace {
using Impl::BonBool;
using Impl::BonDouble;
using Impl::BonLong;
using Impl::BonULong;
using Impl::BonRecord;
using Impl::BonRecordArray;
using Impl::BonScalarArray;
using Impl::BonString;

class Reader {
    std::string text_;
    std::size_t pos_ = 0;
    bool afterSymbol_ = true;
    bool End() const { return pos_ == text_.size(); }
    char Peek() const { return End() ? '\0' : text_[pos_]; }
    static bool Symbol(char c) { return c == '<' || c == '>' || c == '{' || c == '}' || c == '[' || c == ']' || c == ','; }
    bool Trivia() const { return !End() && (static_cast<unsigned char>(Peek()) <= 32 || (Peek() == '#' && pos_ + 1 < text_.size() && text_[pos_ + 1] == '{')); }
    bool Delimiter() const { return End() || Symbol(Peek()) || Peek() == '"' || Peek() == '@' || Trivia(); }
    void SymbolRead() { ++pos_; afterSymbol_ = true; }
    [[noreturn]] void Fail(const char* code, std::size_t p = std::string::npos) const {
        if (p == std::string::npos) p = pos_;
        std::size_t line = 1, start = 0;
        for (std::size_t i = 0; i < p; ++i) if (text_[i] == '\n') { ++line; start = i + 1; }
        throw BonFormatException(code, p, line, p - start + 1);
    }
    void SkipRaw() {
        while (Trivia()) {
            if (Peek() == '#') {
                auto close = text_.find("}#", pos_ + 2);
                if (close == std::string::npos) Fail("BON003");
                pos_ = close + 2;
            } else ++pos_;
        }
    }
    void Skip() {
        auto start = pos_; SkipRaw();
        if (pos_ != start && !afterSymbol_ && !End() && !Symbol(Peek())) Fail("BON002", start);
    }
    void Scan() { while (!Delimiter()) ++pos_; }
    void Expect(char c) {
        if (End() || (Peek() != c && (Peek() == '>' || Peek() == ']' || Peek() == '}'))) Fail("BON004");
        if (Peek() != c) Fail("BON005");
        SymbolRead();
    }
    BonScalarType Annotation() {
        ++pos_; afterSymbol_ = false;
        if (End()) Fail("BON007");
        if (Trivia()) Fail("BON002");
        auto start = pos_; Scan();
        if (pos_ - start != 1) Fail("BON007", start);
        auto type = ParseTypeCode(text_[start]);
        if (!type) Fail("BON007", start);
        return *type;
    }
    BonField Field() {
        if (End()) Fail("BON004");
        auto start = pos_; Scan();
        auto name = text_.substr(start, pos_ - start);
        if (!BonField::IsValidName(name)) Fail("BON006", start);
        afterSymbol_ = false;
        auto end = pos_; SkipRaw();
        if (pos_ != end && !End() && !Symbol(Peek()) && Peek() != '@') Fail("BON006", end);
        pos_ = end; Skip();
        if (End()) return BonField::Untyped(std::move(name));
        if (Peek() == '@') {
            auto type = Annotation(); Skip();
            if (!End() && (Peek() == '<' || Peek() == '[')) Fail("BON018");
            return BonField::Scalar(std::move(name), type);
        }
        if (Peek() == '<') {
            auto schema = Schema(); Skip();
            if (!End() && Peek() == '@') Fail("BON018");
            return BonField::Record(std::move(name), std::move(schema));
        }
        if (Peek() == '[') {
            SymbolRead(); Skip();
            if (End()) Fail("BON004");
            auto field = [&]() -> BonField {
                if (Peek() == ']') { SymbolRead(); return BonField::ScalarArray(std::move(name)); }
                if (Peek() == '@') {
                    auto type = Annotation(); Skip(); Expect(']');
                    return BonField::ScalarArray(std::move(name), type);
                }
                return BonField::RecordArray(std::move(name), Fields(']'));
            }();
            Skip(); if (!End() && Peek() == '@') Fail("BON018");
            return field;
        }
        return BonField::Untyped(std::move(name));
    }
    std::shared_ptr<const BonSchema> Fields(char close) {
        std::vector<BonField> fields;
        std::unordered_set<std::string> names;
        Skip(); if (close == '>' && Peek() == '>') Fail("BON016");
        while (true) {
            Skip(); auto start = pos_;
            auto field = Field();
            if (!names.insert(field.Name()).second) Fail("BON017", start);
            fields.push_back(std::move(field));
            Skip(); if (End()) Fail("BON004");
            if (Peek() == ',') SymbolRead();
            else if (Peek() == close) { SymbolRead(); return std::make_shared<const BonSchema>(std::move(fields)); }
            else if (Peek() == '>' || Peek() == ']' || Peek() == '}') Fail("BON004");
            else Fail("BON005");
        }
    }
    std::shared_ptr<const BonSchema> Schema() { SymbolRead(); return Fields('>'); }
    // unsignedInteger: read an integer as UInt64 (type annotation @U, spec 4.1)
    BonValuePtr Scalar(bool unsignedInteger = false) {
        auto start = pos_;
        if (Peek() == '"') {
            ++pos_; std::string value;
            while (true) {
                auto quote = text_.find('"', pos_);
                if (quote == std::string::npos) Fail("BON003", start);
                value.append(text_, pos_, quote - pos_); pos_ = quote + 1;
                if (Peek() == '"') { value += '"'; ++pos_; }
                else break;
            }
            afterSymbol_ = false; return std::make_shared<BonString>(std::move(value));
        }
        if (Peek() == '@' || Peek() == '#') Fail("BON005");
        Scan(); auto token = text_.substr(start, pos_ - start); afterSymbol_ = false;
        if (token.empty()) Fail("BON005", start);
        if (token == "true" || token == "t" || token == "\xE7\x9C\x9F") return std::make_shared<BonBool>(true);
        if (token == "false" || token == "f" || token == "\xE5\x81\xBD") return std::make_shared<BonBool>(false);
        if (token[0] == '+' || token[0] == '-' || token[0] == '.' || (token[0] >= '0' && token[0] <= '9')) {
            if (token == "-" && Trivia()) Fail("BON002");
            std::size_t i = token[0] == '-' ? 1 : 0, digits = i;
            while (i < token.size() && token[i] >= '0' && token[i] <= '9') ++i;
            bool before = i > digits, dot = i < token.size() && token[i] == '.';
            if (dot) {
                ++i; auto frac = i;
                while (i < token.size() && token[i] >= '0' && token[i] <= '9') ++i;
                if (i != token.size() || (!before && i == frac)) Fail("BON008", start);
                std::string normalized = token;
                if (!before) normalized.insert(digits, "0");
                if (frac == token.size()) normalized += '0';
                errno = 0; char* end = nullptr;
                double number = std::strtod(normalized.c_str(), &end);
                if (std::isinf(number)) Fail("BON010", start);
                return std::make_shared<BonDouble>(number);
            }
            if (!before || i != token.size()) Fail("BON008", start);
            if (token[0] == '-' && token.find_first_not_of('0', 1) == std::string::npos) Fail("BON011", start);
            if (unsignedInteger) {
                if (token[0] == '-') Fail("BON009", start);
                std::uint64_t natural{};
                auto parsed = std::from_chars(token.data(), token.data() + token.size(), natural);
                if (parsed.ec == std::errc::result_out_of_range) Fail("BON009", start);
                if (parsed.ec != std::errc{}) Fail("BON008", start);
                return std::make_shared<BonULong>(natural);
            }
            std::int64_t number{};
            auto result = std::from_chars(token.data(), token.data() + token.size(), number);
            if (result.ec == std::errc::result_out_of_range) Fail("BON009", start);
            if (result.ec != std::errc{}) Fail("BON008", start);
            return std::make_shared<BonLong>(number);
        }
        if (token == "T" || token == "F" || token == "TRUE" || token == "FALSE" || token == "True" || token == "False") Fail("BON012", start);
        Fail("BON005", start);
    }
    BonValuePtr Value(const BonField& field) {
        if (End() || Peek() == ',' || Peek() == '}' || Peek() == ']' || Peek() == '>') return {};
        auto start = pos_;
        if (Peek() == '<') {
            if (field.Kind() == BonFieldKind::Record || field.Kind() == BonFieldKind::RecordArray || field.Kind() == BonFieldKind::ScalarArray) Fail("BON020");
            if (field.Kind() == BonFieldKind::Scalar) Fail("BON022");
            auto schema = Schema(); Skip();
            if (End()) Fail("BON004");
            if (Peek() == '{') return Record(schema, nullptr);
            if (Peek() == '[') return Array(schema, false, {}, false);
            Fail("BON005");
        }
        if (Peek() == '{') {
            if (field.Kind() == BonFieldKind::Record) return Record(field.Schema(), nullptr);
            Fail(field.Kind() == BonFieldKind::Untyped ? "BON019" : "BON022");
        }
        if (Peek() == '[') {
            if (field.Kind() == BonFieldKind::RecordArray) return Array(field.Schema(), false, {}, false);
            if (field.Kind() == BonFieldKind::ScalarArray) return Array({}, true, field.Type(), false);
            if (field.Kind() == BonFieldKind::Untyped) return Array({}, false, {}, false);
            Fail("BON022");
        }
        auto value = Scalar(field.Kind() == BonFieldKind::Scalar && field.Type() == BonScalarType::UInt);
        if (field.Kind() != BonFieldKind::Untyped && (field.Kind() != BonFieldKind::Scalar || value->GetBonType() != ToBonType(*field.Type()))) Fail("BON022", start);
        return value;
    }
    std::shared_ptr<BonRecord> Record(std::shared_ptr<const BonSchema> schema, std::vector<std::optional<BonType>>* inferred) {
        SymbolRead(); std::vector<BonValuePtr> values;
        while (true) {
            Skip(); auto start = pos_;
            if (values.size() >= schema->Count()) Fail("BON024");
            const auto& field = schema->At(values.size()); auto value = Value(field);
            if (value && inferred && field.Kind() == BonFieldKind::Untyped) {
                auto& type = (*inferred)[values.size()];
                if (type && *type != value->GetBonType()) Fail("BON023", start);
                type = value->GetBonType();
            }
            values.push_back(std::move(value)); Skip();
            if (End()) Fail("BON004");
            if (Peek() == ',') SymbolRead();
            else if (Peek() == '}') { SymbolRead(); values.resize(schema->Count()); return std::make_shared<BonRecord>(schema, std::move(values)); }
            else if (Peek() == ']' || Peek() == '>') Fail("BON004");
            else Fail("BON005");
        }
    }
    BonValuePtr Array(std::shared_ptr<const BonSchema> schema, bool scalarField, std::optional<BonScalarType> declared, bool top) {
        SymbolRead(); Skip();
        if (Peek() == '<') {
            if (schema || scalarField) Fail("BON020");
            schema = Schema();
        } else if (Peek() == '@') {
            if (top) Fail("BON015");
            if (schema || declared) Fail("BON020");
            declared = Annotation();
        }
        if (schema) {
            std::vector<std::shared_ptr<IBonRecord>> rows;
            std::vector<std::optional<BonType>> inferred(schema->Count());
            while (true) {
                Skip(); if (End()) Fail("BON004");
                if (Peek() == ']') { SymbolRead(); return std::make_shared<BonRecordArray>(schema, std::move(rows)); }
                if (Peek() != '{') ArrayError();
                rows.push_back(Record(schema, &inferred));
            }
        }
        if (top) Fail("BON015");
        std::vector<std::shared_ptr<IBonScalarValue>> items;
        auto inferred = declared;
        while (true) {
            Skip(); if (End()) Fail("BON004");
            if (Peek() == ']') { SymbolRead(); return std::make_shared<BonScalarArray>(declared, inferred, std::move(items)); }
            if (Peek() != '{') ArrayError();
            SymbolRead(); Skip();
            std::shared_ptr<IBonScalarValue> value;
            if (End()) Fail("BON004");
            if (Peek() == ',') Fail("BON025");
            if (Peek() == '{' || Peek() == '[' || Peek() == '<') Fail("BON026");
            if (Peek() != '}') {
                auto start = pos_; value = std::dynamic_pointer_cast<IBonScalarValue>(Scalar(declared == BonScalarType::UInt));
                auto type = ToBonScalarType(value->GetBonType());
                if (declared && *declared != *type) Fail("BON022", start);
                if (inferred && *inferred != *type) Fail("BON023", start);
                inferred = type; Skip();
            }
            if (End() || Peek() == ']' || Peek() == '>') Fail("BON004");
            if (Peek() == ',') Fail("BON025");
            if (Peek() != '}') Fail("BON005");
            SymbolRead(); items.push_back(std::move(value));
        }
    }
    [[noreturn]] void ArrayError() const {
        if (Peek() == '<' || Peek() == '@') Fail("BON021");
        if (Peek() == '}' || Peek() == '>') Fail("BON004");
        Fail("BON005");
    }
    void ValidateUtf8() {
        for (std::size_t i = 0; i < text_.size();) {
            unsigned char c = static_cast<unsigned char>(text_[i]);
            if (c == 0) Fail("BON001", i);
            if (c < 0x80) { ++i; continue; }
            int length = c >= 0xC2 && c <= 0xDF ? 2 : c >= 0xE0 && c <= 0xEF ? 3 : c >= 0xF0 && c <= 0xF4 ? 4 : 0;
            if (!length || i + length > text_.size()) Fail("BON001", i);
            for (int j = 1; j < length; ++j) if ((static_cast<unsigned char>(text_[i + j]) & 0xC0) != 0x80) Fail("BON001", i);
            unsigned char b = static_cast<unsigned char>(text_[i + 1]);
            if ((c == 0xE0 && b < 0xA0) || (c == 0xED && b >= 0xA0) || (c == 0xF0 && b < 0x90) || (c == 0xF4 && b >= 0x90)) Fail("BON001", i);
            i += length;
        }
    }
public:
    explicit Reader(std::string_view text) : text_(text) { ValidateUtf8();
        if (text_.size() >= 3 && text_.compare(0, 3, "\xEF\xBB\xBF") == 0) pos_ = 3;
    }
    BonValuePtr Document() {
        Skip(); if (Peek() != '<') Fail("BON013");
        auto schema = Schema(); Skip(); if (End()) Fail("BON013");
        BonValuePtr value;
        if (Peek() == '{') value = Record(schema, nullptr);
        else if (Peek() == '[') value = Array(schema, false, {}, true);
        else Fail("BON005");
        Skip(); if (!End()) {
            if (Peek() == '}' || Peek() == ']' || Peek() == '>') Fail("BON004");
            if (Peek() == ',' || Peek() == '@') Fail("BON005");
            Fail("BON014");
        }
        return value;
    }
};
} // namespace

BonValuePtr BonParser::Parse(std::string_view text) { return Reader(text).Document(); }
BonValuePtr BonParser::Parse(std::istream& stream) {
    std::string text((std::istreambuf_iterator<char>(stream)), std::istreambuf_iterator<char>());
    return Parse(text);
}
BonValuePtr BonParser::ParseFile(const std::string& path) {
    std::ifstream stream(path, std::ios::binary);
    if (!stream) throw std::ios_base::failure("cannot open BON file: " + path);
    return Parse(stream);
}
} // namespace Bwerenzahca::Text::Bon
