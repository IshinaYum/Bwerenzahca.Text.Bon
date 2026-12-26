#include "pch.h"
#include "BonValueImpl.h"

namespace Bwerenzahca::Text::Bon {

namespace {

BonScalarType ScalarTypeOf(const IBonScalarValue& value) {
    const auto type = ToBonScalarType(value.GetBonType());
    if (!type) throw std::invalid_argument("unsupported scalar value type");
    return *type;
}

bool SameSchema(const std::shared_ptr<const BonSchema>& actual, const std::shared_ptr<const BonSchema>& expected) {
    return actual && expected && *actual == *expected;
}

bool MatchesField(const BonField& field, const IBonValue& value) {
    switch (field.Kind()) {
    case BonFieldKind::Untyped:
        // 符号なし整数は型注釈 @U の位置にだけ書ける（仕様 4.3）
        if (dynamic_cast<const IBonScalarValue*>(&value)) return value.GetBonType() != BonType::UInt;
        return dynamic_cast<const IBonRecord*>(&value)
            || dynamic_cast<const IBonRecordArray*>(&value) || dynamic_cast<const IBonScalarArray*>(&value);
    case BonFieldKind::Scalar: {
        auto scalar = dynamic_cast<const IBonScalarValue*>(&value);
        return scalar && field.Type() && ScalarTypeOf(*scalar) == *field.Type();
    }
    case BonFieldKind::Record: {
        auto record = dynamic_cast<const IBonRecord*>(&value);
        return record && SameSchema(record->Schema(), field.Schema());
    }
    case BonFieldKind::RecordArray: {
        auto records = dynamic_cast<const IBonRecordArray*>(&value);
        return records && SameSchema(records->Schema(), field.Schema());
    }
    case BonFieldKind::ScalarArray: {
        auto scalars = dynamic_cast<const IBonScalarArray*>(&value);
        if (!scalars) return false;
        const auto type = field.Type();
        if (!type) return true;
        const auto declared = scalars->ElementType();
        const auto inferred = scalars->InferredType();
        return (!declared || *declared == *type) && (!inferred || *inferred == *type);
    }
    }
    return false;
}

} // namespace

std::shared_ptr<IBonBool> MakeBonBool(bool value) { return std::make_shared<Impl::BonBool>(value); }
std::shared_ptr<IBonInt> MakeBonInt(std::int32_t value) { return std::make_shared<Impl::BonInt>(value); }
std::shared_ptr<IBonLong> MakeBonLong(std::int64_t value) { return std::make_shared<Impl::BonLong>(value); }
std::shared_ptr<IBonULong> MakeBonULong(std::uint64_t value) { return std::make_shared<Impl::BonULong>(value); }
std::shared_ptr<IBonDouble> MakeBonDouble(double value) { return std::make_shared<Impl::BonDouble>(value); }
std::shared_ptr<IBonString> MakeBonString(std::string value) { return std::make_shared<Impl::BonString>(std::move(value)); }

std::shared_ptr<IBonRecord> MakeBonRecord(std::shared_ptr<const BonSchema> schema, std::vector<BonValuePtr> values) {
    if (!schema) throw std::invalid_argument("schema is null");
    if (values.size() > schema->Count()) {
        throw std::invalid_argument("the number of values exceeds the number of schema fields");
    }
    for (std::size_t i = 0; i < values.size(); ++i) {
        if (values[i] && !MatchesField(schema->At(i), *values[i])) {
            throw std::invalid_argument("value does not match field definition: " + schema->At(i).Name());
        }
    }
    values.resize(schema->Count());
    return std::make_shared<Impl::BonRecord>(std::move(schema), std::move(values));
}

std::shared_ptr<IBonRecordArray> MakeBonRecordArray(
    std::shared_ptr<const BonSchema> schema, std::vector<std::shared_ptr<IBonRecord>> records) {
    if (!schema) throw std::invalid_argument("schema is null");
    const auto& fields = schema->Fields();
    std::vector<std::optional<BonType>> inferred(fields.size());
    for (std::size_t row = 0; row < records.size(); ++row) {
        const auto& record = records[row];
        if (!record || !SameSchema(record->Schema(), schema)) {
            throw std::invalid_argument("record schema does not match at row " + std::to_string(row));
        }
        for (std::size_t column = 0; column < fields.size(); ++column) {
            const auto& value = record->At(column);
            if (fields[column].Kind() != BonFieldKind::Untyped || !value) continue;
            const auto type = value->GetBonType();
            if (inferred[column] && *inferred[column] != type) {
                throw std::invalid_argument("value type of field " + fields[column].Name()
                    + " does not match at row " + std::to_string(row));
            }
            inferred[column] = type;
        }
    }
    return std::make_shared<Impl::BonRecordArray>(std::move(schema), std::move(records));
}

std::shared_ptr<IBonScalarArray> MakeBonScalarArray(
    std::optional<BonScalarType> elementType, std::vector<std::shared_ptr<IBonScalarValue>> values) {
    if (elementType) ToBonType(*elementType); // 未定義の値なら std::invalid_argument
    auto inferred = elementType;
    for (std::size_t i = 0; i < values.size(); ++i) {
        if (!values[i]) continue;
        const auto actual = ScalarTypeOf(*values[i]);
        if (inferred && *inferred != actual) {
            throw std::invalid_argument("element type does not match at index " + std::to_string(i));
        }
        if (actual == BonScalarType::UInt && !elementType) {
            // 符号なし整数は型注釈 @U の位置にだけ書ける（仕様 4.3）
            throw std::invalid_argument("unsigned integer element requires element type UInt at index " + std::to_string(i));
        }
        inferred = actual;
    }
    return std::make_shared<Impl::BonScalarArray>(elementType, inferred, std::move(values));
}

} // namespace Bwerenzahca::Text::Bon
