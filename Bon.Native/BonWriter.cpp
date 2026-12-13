#include "pch.h"
#include "BonWriter.h"
#include <charconv>
#include <cmath>
#include <fstream>
#include <iterator>
#include <limits>
#include <optional>
#include <stdexcept>
#include <vector>

namespace Bwerenzahca::Text::Bon {

namespace {

bool IsWhitespace(char c) noexcept {
    const auto u = static_cast<unsigned char>(c);
    return u >= 0x01 && u <= 0x20;
}

void ValidateOptions(const BonWriterOptions& options) {
    for (const char c : options.indentText) {
        if (!IsWhitespace(c)) throw std::invalid_argument("indentText must consist of U+0001-U+0020 characters");
    }
    if (options.newLine != "\n" && options.newLine != "\r\n") {
        throw std::invalid_argument("newLine must be \"\\n\" or \"\\r\\n\"");
    }
}

/// UTF-8 として正しく、U+0000 を含まなければ true（仕様 1章、3.1）
bool IsWritableText(std::string_view text) noexcept {
    for (std::size_t i = 0; i < text.size();) {
        const auto c = static_cast<unsigned char>(text[i]);
        if (c == 0) return false;
        if (c < 0x80) { ++i; continue; }
        const std::size_t length = c >= 0xC2 && c <= 0xDF ? 2 : c >= 0xE0 && c <= 0xEF ? 3 : c >= 0xF0 && c <= 0xF4 ? 4 : 0;
        if (length == 0 || i + length > text.size()) return false;
        for (std::size_t j = 1; j < length; ++j) {
            if ((static_cast<unsigned char>(text[i + j]) & 0xC0) != 0x80) return false;
        }
        const auto b = static_cast<unsigned char>(text[i + 1]);
        if ((c == 0xE0 && b < 0xA0) || (c == 0xED && b >= 0xA0) || (c == 0xF0 && b < 0x90) || (c == 0xF4 && b >= 0x90)) return false;
        i += length;
    }
    return true;
}

std::optional<BonScalarType> ScalarTypeOf(const IBonValue& value) noexcept {
    return ToBonScalarType(value.GetBonType());
}

bool SameSchema(const std::shared_ptr<const BonSchema>& a, const std::shared_ptr<const BonSchema>& b) noexcept {
    return a && b && *a == *b;
}

class TextBuilder {
public:
    explicit TextBuilder(const BonWriterOptions& options) : options_(options) {}

    void Document(const IBonValue& value) {
        if (auto record = dynamic_cast<const IBonRecord*>(&value)) {
            Schema(RequireSchema(record->Schema()), '<', '>');
            Record(*record, 0);
        } else if (auto records = dynamic_cast<const IBonRecordArray*>(&value)) {
            Schema(RequireSchema(records->Schema()), '<', '>');
            RecordArray(*records, 0);
        } else {
            throw std::invalid_argument("top-level value must be a record or a record array");
        }
        if (options_.indented) out_ += options_.newLine;
    }

    std::string& Text() noexcept { return out_; }

private:
    static const BonSchema& RequireSchema(const std::shared_ptr<const BonSchema>& schema) {
        if (!schema) throw std::invalid_argument("schema is null");
        return *schema;
    }

    // スキーマ

    void Schema(const BonSchema& schema, char open, char close) {
        out_ += open;
        bool first = true;
        for (const auto& field : schema) {
            if (!first) Comma();
            first = false;
            Field(field);
        }
        out_ += close;
    }

    void Field(const BonField& field) {
        out_ += field.Name();
        switch (field.Kind()) {
        case BonFieldKind::Untyped:
            break;
        case BonFieldKind::Scalar:
            out_ += '@';
            out_ += ToTypeCode(*field.Type());
            break;
        case BonFieldKind::Record:
            Schema(*field.Schema(), '<', '>');
            break;
        case BonFieldKind::RecordArray:
            Schema(*field.Schema(), '[', ']');
            break;
        case BonFieldKind::ScalarArray:
            out_ += '[';
            if (field.Type()) {
                out_ += '@';
                out_ += ToTypeCode(*field.Type());
            }
            out_ += ']';
            break;
        }
    }

    // 値

    /// {...} を書く。末尾の空欄は省略する（仕様 5.1.1）
    void Record(const IBonRecord& record, std::size_t level) {
        const auto& schema = RequireSchema(record.Schema());
        const auto count = record.Count();
        if (count > schema.Count()) throw std::invalid_argument("the number of values exceeds the number of schema fields");
        auto end = count;
        while (end > 0 && !record.At(end - 1)) --end;
        out_ += '{';
        for (std::size_t i = 0; i < end; ++i) {
            if (i > 0) Comma();
            if (const auto& value = record.At(i)) FieldValue(schema.At(i), *value, level);
        }
        out_ += '}';
    }

    /// フィールドの値を書く。スキーマは親で定義されていなければ値側に書く（仕様 6.1、6.3）
    void FieldValue(const BonField& field, const IBonValue& value, std::size_t level) {
        switch (field.Kind()) {
        case BonFieldKind::Untyped:
            if (auto scalar = dynamic_cast<const IBonScalarValue*>(&value)) {
                // 符号なし整数は型注釈 @U の位置にだけ書ける（仕様 4.3）
                if (scalar->GetBonType() == BonType::UInt) break;
                Scalar(*scalar);
                return;
            }
            if (auto record = dynamic_cast<const IBonRecord*>(&value)) {
                Schema(RequireSchema(record->Schema()), '<', '>');
                Record(*record, level);
                return;
            }
            if (auto records = dynamic_cast<const IBonRecordArray*>(&value)) {
                Schema(RequireSchema(records->Schema()), '<', '>');
                RecordArray(*records, level);
                return;
            }
            if (auto scalars = dynamic_cast<const IBonScalarArray*>(&value)) {
                ScalarArray(*scalars, scalars->ElementType(), std::nullopt);
                return;
            }
            break;
        case BonFieldKind::Scalar:
            if (auto scalar = dynamic_cast<const IBonScalarValue*>(&value); scalar && ScalarTypeOf(*scalar) == field.Type()) {
                Scalar(*scalar);
                return;
            }
            break;
        case BonFieldKind::Record:
            if (auto record = dynamic_cast<const IBonRecord*>(&value); record && SameSchema(record->Schema(), field.Schema())) {
                Record(*record, level);
                return;
            }
            break;
        case BonFieldKind::RecordArray:
            if (auto records = dynamic_cast<const IBonRecordArray*>(&value); records && SameSchema(records->Schema(), field.Schema())) {
                RecordArray(*records, level);
                return;
            }
            break;
        case BonFieldKind::ScalarArray:
            if (auto scalars = dynamic_cast<const IBonScalarArray*>(&value)) {
                // 親が要素の型を指定していれば値側には書かない（仕様 6.4）
                if (field.Type()) {
                    ScalarArray(*scalars, std::nullopt, field.Type());
                } else {
                    ScalarArray(*scalars, scalars->ElementType(), std::nullopt);
                }
                return;
            }
            break;
        }
        throw std::invalid_argument("value does not match field definition: " + field.Name());
    }

    /// レコード配列の [...] を書く。スキーマは呼び出し側で書く。
    /// 型注釈のないフィールドの型は行ごとに一致しなければならない（仕様 4.3）
    void RecordArray(const IBonRecordArray& records, std::size_t level) {
        const auto& schema = RequireSchema(records.Schema());
        std::vector<std::optional<BonType>> inferred(schema.Count());
        out_ += '[';
        const auto count = records.Count();
        for (std::size_t row = 0; row < count; ++row) {
            const auto& record = records.At(row);
            if (!record || !SameSchema(record->Schema(), records.Schema())) {
                throw std::invalid_argument("record schema does not match at row " + std::to_string(row));
            }
            for (std::size_t column = 0; column < schema.Count() && column < record->Count(); ++column) {
                const auto& value = record->At(column);
                if (!value || schema.At(column).Kind() != BonFieldKind::Untyped) continue;
                auto& type = inferred[column];
                if (type && *type != value->GetBonType()) {
                    throw std::invalid_argument("value type of field " + schema.At(column).Name() + " does not match at row " + std::to_string(row));
                }
                type = value->GetBonType();
            }
            if (options_.indented) NewLine(level + 1);
            Record(*record, level + 1);
        }
        if (options_.indented && count > 0) NewLine(level);
        out_ += ']';
    }

    /// スカラー配列の [@T {...} ...] を書く
    /// @param annotation 配列の先頭に書く型注釈
    /// @param declared 親で指定された要素の型
    void ScalarArray(const IBonScalarArray& scalars, std::optional<BonScalarType> annotation, std::optional<BonScalarType> declared) {
        auto expected = annotation ? annotation : declared;
        out_ += '[';
        bool first = true;
        if (annotation) {
            out_ += '@';
            out_ += ToTypeCode(*annotation);
            first = false;
        }
        const auto count = scalars.Count();
        for (std::size_t i = 0; i < count; ++i) {
            if (options_.indented && !first) out_ += ' ';
            first = false;
            out_ += '{';
            if (const auto& item = scalars.At(i)) {
                const auto type = ScalarTypeOf(*item);
                if (!type || (expected && *expected != *type)
                    || (*type == BonScalarType::UInt && !annotation && !declared)) {
                    throw std::invalid_argument("element type does not match at index " + std::to_string(i));
                }
                expected = type;
                Scalar(*item);
            }
            out_ += '}';
        }
        out_ += ']';
    }

    // リテラル

    void Scalar(const IBonScalarValue& value) {
        switch (value.GetBonType()) {
        case BonType::Bool:
            out_ += value.ToBool() ? 't' : 'f';
            return;
        case BonType::Int:
            out_ += std::to_string(value.ToLong());
            return;
        case BonType::UInt:
            out_ += std::to_string(value.ToULong());
            return;
        case BonType::Float:
            Double(value.ToDouble());
            return;
        case BonType::String:
            if (auto text = dynamic_cast<const IBonString*>(&value)) {
                String(text->Value());
            } else {
                String(value.ToStr());
            }
            return;
        default:
            throw std::invalid_argument("unsupported scalar value type");
        }
    }

    /// 小数を指数表記なしで、往復変換できる最短の桁数で書く。小数点は必ず含める（仕様 3.4）
    void Double(double value) {
        if (!std::isfinite(value)) throw std::invalid_argument("NaN or infinity cannot be written");
        char buffer[64];
        const auto result = std::to_chars(std::begin(buffer), std::end(buffer), value, std::chars_format::scientific);
        if (result.ec != std::errc{}) throw std::runtime_error("failed to format floating-point value");
        std::string_view text(buffer, static_cast<std::size_t>(result.ptr - buffer));
        const bool negative = text.front() == '-';
        if (negative) text.remove_prefix(1);
        const auto e = text.find('e');
        int exponent = 0;
        // 指数部は常に符号付き（e+01、e-05 など）
        std::from_chars(text.data() + e + 2, text.data() + text.size(), exponent);
        if (text[e + 1] == '-') exponent = -exponent;
        const auto mantissa = text.substr(0, e);
        std::string digits;
        std::ptrdiff_t point = static_cast<std::ptrdiff_t>(mantissa.size());
        for (std::size_t i = 0; i < mantissa.size(); ++i) {
            if (mantissa[i] == '.') point = static_cast<std::ptrdiff_t>(i);
            else digits += mantissa[i];
        }
        point += exponent;
        const auto size = static_cast<std::ptrdiff_t>(digits.size());
        if (negative) out_ += '-';
        if (point <= 0) {
            out_ += "0.";
            out_.append(static_cast<std::size_t>(-point), '0');
            out_ += digits;
        } else if (point >= size) {
            out_ += digits;
            out_.append(static_cast<std::size_t>(point - size), '0');
            out_ += ".0";
        } else {
            out_.append(digits, 0, static_cast<std::size_t>(point));
            out_ += '.';
            out_.append(digits, static_cast<std::size_t>(point));
        }
    }

    /// 文字列を " で囲み、" を "" にして書く（仕様 3.4）
    void String(std::string_view value) {
        if (!IsWritableText(value)) throw std::invalid_argument("string must be valid UTF-8 without U+0000");
        out_ += '"';
        for (const char c : value) {
            if (c == '"') out_ += '"';
            out_ += c;
        }
        out_ += '"';
    }

    // 区切り

    void Comma() { out_ += options_.indented ? ", " : ","; }

    void NewLine(std::size_t level) {
        out_ += options_.newLine;
        for (std::size_t i = 0; i < level; ++i) out_ += options_.indentText;
    }

    const BonWriterOptions& options_;
    std::string out_;
};

} // namespace

std::string BonWriter::Write(const IBonValue& value, const BonWriterOptions& options) {
    ValidateOptions(options);
    TextBuilder builder(options);
    builder.Document(value);
    return std::move(builder.Text());
}

void BonWriter::Write(std::ostream& stream, const IBonValue& value, const BonWriterOptions& options) {
    const auto text = Write(value, options);
    stream.write(text.data(), static_cast<std::streamsize>(text.size()));
}

void BonWriter::WriteFile(const std::string& path, const IBonValue& value, const BonWriterOptions& options) {
    const auto text = Write(value, options);
    std::ofstream stream(path, std::ios::binary | std::ios::trunc);
    if (!stream) throw std::ios_base::failure("cannot open BON file: " + path);
    stream.write(text.data(), static_cast<std::streamsize>(text.size()));
    if (!stream) throw std::ios_base::failure("cannot write BON file: " + path);
}

} // namespace Bwerenzahca::Text::Bon
