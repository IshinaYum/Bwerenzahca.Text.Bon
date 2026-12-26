#pragma once
#include "BonContainers.h"
#include "BonExport.h"
#include <istream>
#include <string_view>

namespace Bwerenzahca::Text::Bon {

class BON_API BonFormatException final : public std::runtime_error {
public:
    std::string code;
    std::size_t position;
    std::size_t line;
    std::size_t column;
    BonFormatException(std::string c, std::size_t p, std::size_t l, std::size_t col);
};

class BON_API BonParser final {
public:
    // Input is UTF-8. A leading UTF-8 BOM is accepted.
    static BonValuePtr Parse(std::string_view text);
    static BonValuePtr Parse(std::istream& stream);
    static BonValuePtr ParseFile(const std::string& path);
};

} // namespace Bwerenzahca::Text::Bon
