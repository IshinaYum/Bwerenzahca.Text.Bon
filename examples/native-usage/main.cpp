#include "BonContainers.h"
#include "BonParser.h"
#include "BonWriter.h"
#include <iostream>

using namespace Bwerenzahca::Text::Bon;

int main() {
    try {
        // 読み込み
        auto value = BonParser::Parse(R"(<id@I, name@S>{1, "Alice"})");
        auto record = std::dynamic_pointer_cast<IBonRecord>(value);
        auto name = std::dynamic_pointer_cast<IBonScalarValue>(record->At("name"));
        std::cout << name->ToStr() << '\n';

        // 書き出し
        auto schema = MakeBonSchema({
            BonField::Scalar("id", BonScalarType::Int),
            BonField::Scalar("name", BonScalarType::String),
        });
        auto output = MakeBonRecord(schema, { MakeBonInt(2), MakeBonString("Bob") });
        std::cout << BonWriter::Write(*output) << '\n';  // <id@I,name@S>{2,"Bob"}
    } catch (const BonFormatException& e) {
        std::cerr << e.code << ' ' << e.line << ':' << e.column << '\n';
        return 1;
    }
}
