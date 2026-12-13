#include "BonContainers.h"
#include "BonParser.h"
#include "BonValue.h"

#include <filesystem>
#include <iostream>
#include <memory>
#include <stdexcept>
#include <string>
#include <string_view>

using namespace Bwerenzahca::Text::Bon;

namespace {

void WriteIndent(std::size_t depth) {
    for (std::size_t i = 0; i < depth; ++i) std::cout << "  ";
}

void WriteString(std::string_view value) {
    constexpr char hex[] = "0123456789abcdef";
    std::cout << '"';
    for (const unsigned char character : value) {
        switch (character) {
        case '"': std::cout << "\\\""; break;
        case '\\': std::cout << "\\\\"; break;
        case '\b': std::cout << "\\b"; break;
        case '\f': std::cout << "\\f"; break;
        case '\n': std::cout << "\\n"; break;
        case '\r': std::cout << "\\r"; break;
        case '\t': std::cout << "\\t"; break;
        default:
            if (character < 0x20) {
                std::cout << "\\u00" << hex[character >> 4] << hex[character & 0x0f];
            } else {
                std::cout << static_cast<char>(character);
            }
        }
    }
    std::cout << '"';
}

void WriteValue(const BonValuePtr& value, std::size_t depth);

void WriteRecord(const IBonRecord& record, std::size_t depth) {
    std::cout << '{';
    for (std::size_t i = 0; i < record.Count(); ++i) {
        std::cout << (i == 0 ? "\n" : ",\n");
        WriteIndent(depth + 1);
        WriteString(record.Schema()->At(i).Name());
        std::cout << ": ";
        WriteValue(record.At(i), depth + 1);
    }
    if (record.Count() != 0) {
        std::cout << '\n';
        WriteIndent(depth);
    }
    std::cout << '}';
}

void WriteRecordArray(const IBonRecordArray& records, std::size_t depth) {
    std::cout << '[';
    for (std::size_t i = 0; i < records.Count(); ++i) {
        std::cout << (i == 0 ? "\n" : ",\n");
        WriteIndent(depth + 1);
        WriteValue(records.At(i), depth + 1);
    }
    if (records.Count() != 0) {
        std::cout << '\n';
        WriteIndent(depth);
    }
    std::cout << ']';
}

void WriteScalarArray(const IBonScalarArray& values, std::size_t depth) {
    std::cout << '[';
    for (std::size_t i = 0; i < values.Count(); ++i) {
        std::cout << (i == 0 ? "\n" : ",\n");
        WriteIndent(depth + 1);
        WriteValue(values.At(i), depth + 1);
    }
    if (values.Count() != 0) {
        std::cout << '\n';
        WriteIndent(depth);
    }
    std::cout << ']';
}

void WriteScalar(const IBonScalarValue& scalar) {
    switch (scalar.GetBonType()) {
    case BonType::Bool:
        std::cout << (scalar.ToBool() ? "true" : "false");
        break;
    case BonType::Int:
    case BonType::UInt:
    case BonType::Float:
        std::cout << scalar.ToStr();
        break;
    case BonType::String:
        WriteString(scalar.ToStr());
        break;
    default:
        throw std::runtime_error("Unsupported BON scalar type");
    }
}

void WriteValue(const BonValuePtr& value, std::size_t depth) {
    if (!value) {
        std::cout << "null";
        return;
    }

    switch (value->GetBonType()) {
    case BonType::Record:
        WriteRecord(*std::dynamic_pointer_cast<IBonRecord>(value), depth);
        break;
    case BonType::RecordArray:
        WriteRecordArray(*std::dynamic_pointer_cast<IBonRecordArray>(value), depth);
        break;
    case BonType::ScalarArray:
        WriteScalarArray(*std::dynamic_pointer_cast<IBonScalarArray>(value), depth);
        break;
    case BonType::Bool:
    case BonType::Int:
    case BonType::UInt:
    case BonType::Float:
    case BonType::String:
        WriteScalar(*std::dynamic_pointer_cast<IBonScalarValue>(value));
        break;
    default:
        throw std::runtime_error("Unsupported BON value type");
    }
}

} // namespace

int main(int argc, char* argv[]) {
    try {
        if (argc > 2) throw std::invalid_argument("Usage: Bon.JsonExample [input.bon]");
        const auto inputPath = argc == 2
            ? std::filesystem::path(argv[1])
            : std::filesystem::path(argv[0]).parent_path() / "data" / "001.bon";
        const auto path = inputPath.string();
        const auto value = BonParser::ParseFile(path);
        WriteValue(value, 0);
        std::cout << '\n';
        return 0;
    } catch (const std::exception& error) {
        std::cerr << error.what() << '\n';
        return 1;
    }
}
