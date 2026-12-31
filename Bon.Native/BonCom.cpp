#include "pch.h"
#include "BonCom.h"
#include "BonParser.h"
#include "BonWriter.h"
#include <atomic>
#include <cstring>
#include <limits>
#include <new>
#include <optional>
#include <stdexcept>
#include <string>
#include <string_view>
#include <vector>

namespace Bwerenzahca::Text::Bon::Abi {
namespace {

HRESULT TranslateException() noexcept {
    try { throw; }
    catch (const BonFormatException&) { return HRESULT_FROM_WIN32(ERROR_INVALID_DATA); }
    catch (const std::bad_alloc&) { return E_OUTOFMEMORY; }
    catch (const std::invalid_argument&) { return E_INVALIDARG; }
    catch (const std::out_of_range&) { return HRESULT_FROM_WIN32(ERROR_INVALID_INDEX); }
    catch (...) { return E_FAIL; }
}

HRESULT CopyText(const std::string& text, char* buffer, uint64_t capacity,
    uint64_t* length) noexcept {
    if (!length || (!buffer && capacity)) return E_POINTER;
    *length = text.size();
    if (capacity < text.size()) return HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER);
    if (!buffer && !text.empty()) return HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER);
    if (!text.empty()) std::memcpy(buffer, text.data(), text.size());
    return S_OK;
}

template<class... T> class RefObject : public T... {
    std::atomic<ULONG> refs_{1};
protected:
    // Release deletes through this class, so derived members need a virtual destructor.
    // It is declared after the interface methods and does not change their vtable slots.
    virtual ~RefObject() = default;
public:
    ULONG STDMETHODCALLTYPE AddRef() noexcept override { return ++refs_; }
    ULONG STDMETHODCALLTYPE Release() noexcept override {
        const ULONG left = --refs_;
        if (!left) delete this;
        return left;
    }
};

class SchemaAdapter final : public RefObject<IBonSchema> {
    std::shared_ptr<const BonSchema> schema_;
public:
    explicit SchemaAdapter(std::shared_ptr<const BonSchema> schema) : schema_(std::move(schema)) {}
    const std::shared_ptr<const BonSchema>& NativeSchema() const noexcept { return schema_; }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id, void** output) noexcept override {
        if (!output) return E_POINTER;
        *output = nullptr;
        if (IsEqualGUID(id, IID_IUnknown) || IsEqualGUID(id, IID_IBonSchema)) {
            *output = static_cast<IBonSchema*>(this); AddRef(); return S_OK;
        }
        return E_NOINTERFACE;
    }
    HRESULT STDMETHODCALLTYPE GetCount(uint64_t* count) noexcept override {
        if (!count) return E_POINTER;
        *count = schema_->Count(); return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetFieldName(uint64_t index, char* buffer,
        uint64_t capacity, uint64_t* length) noexcept override {
        if (!length || (!buffer && capacity)) return E_POINTER;
        if (index >= schema_->Count()) return HRESULT_FROM_WIN32(ERROR_INVALID_INDEX);
        return CopyText(schema_->At(static_cast<size_t>(index)).Name(), buffer, capacity, length);
    }
    HRESULT STDMETHODCALLTYPE GetFieldInfo(uint64_t index, int32_t* kind,
        int32_t* scalarType, IBonSchema** nested) noexcept override {
        if (!kind || !scalarType || !nested) return E_POINTER;
        *nested = nullptr;
        if (index >= schema_->Count()) return HRESULT_FROM_WIN32(ERROR_INVALID_INDEX);
        try {
            const auto& field = schema_->At(static_cast<size_t>(index));
            *kind = static_cast<int32_t>(field.Kind());
            *scalarType = field.Type() ? static_cast<int32_t>(*field.Type()) : -1;
            if (field.Schema()) *nested = new SchemaAdapter(field.Schema());
            return S_OK;
        } catch (...) { return TranslateException(); }
    }
};

class ValueAdapter final : public RefObject<IBonValue> {
    BonValuePtr value_;
public:
    explicit ValueAdapter(BonValuePtr value) : value_(std::move(value)) {}
    const BonValuePtr& NativeValue() const noexcept { return value_; }
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id, void** output) noexcept override {
        if (!output) return E_POINTER;
        *output = nullptr;
        if (IsEqualGUID(id, IID_IUnknown) || IsEqualGUID(id, IID_IBonValue)) {
            *output = static_cast<IBonValue*>(this); AddRef(); return S_OK;
        }
        return E_NOINTERFACE;
    }
    HRESULT STDMETHODCALLTYPE GetType(int32_t* type) noexcept override {
        if (!type) return E_POINTER;
        *type = static_cast<int32_t>(value_->GetBonType()); return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetBool(int32_t* result) noexcept override {
        if (!result) return E_POINTER;
        auto v = std::dynamic_pointer_cast<IBonBool>(value_);
        if (!v) return E_INVALIDARG;
        *result = v->Value() ? 1 : 0; return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetInt64(int64_t* result) noexcept override {
        if (!result) return E_POINTER;
        auto v = std::dynamic_pointer_cast<IBonScalarValue>(value_);
        if (!v || value_->GetBonType() != BonType::Int) return E_INVALIDARG;
        try { *result = v->ToLong(); return S_OK; } catch (...) { return TranslateException(); }
    }
    HRESULT STDMETHODCALLTYPE GetUInt64(uint64_t* result) noexcept override {
        if (!result) return E_POINTER;
        auto v = std::dynamic_pointer_cast<IBonULong>(value_);
        if (!v) return E_INVALIDARG;
        *result = v->Value(); return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetDouble(double* result) noexcept override {
        if (!result) return E_POINTER;
        auto v = std::dynamic_pointer_cast<IBonDouble>(value_);
        if (!v) return E_INVALIDARG;
        *result = v->Value(); return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetString(char* buffer, uint64_t capacity,
        uint64_t* length) noexcept override {
        if (!length || (!buffer && capacity)) return E_POINTER;
        auto v = std::dynamic_pointer_cast<IBonString>(value_);
        if (!v) return E_INVALIDARG;
        return CopyText(v->Value(), buffer, capacity, length);
    }
    HRESULT STDMETHODCALLTYPE GetCount(uint64_t* count) noexcept override {
        if (!count) return E_POINTER;
        if (auto v = std::dynamic_pointer_cast<IBonRecord>(value_)) *count = v->Count();
        else if (auto v = std::dynamic_pointer_cast<IBonRecordArray>(value_)) *count = v->Count();
        else if (auto v = std::dynamic_pointer_cast<IBonScalarArray>(value_)) *count = v->Count();
        else return E_INVALIDARG;
        return S_OK;
    }
    HRESULT STDMETHODCALLTYPE GetAt(uint64_t index, IBonValue** result) noexcept override {
        if (!result) return E_POINTER;
        *result = nullptr;
        try {
            BonValuePtr child;
            if (auto v = std::dynamic_pointer_cast<IBonRecord>(value_)) {
                if (index >= v->Count()) return HRESULT_FROM_WIN32(ERROR_INVALID_INDEX);
                child = v->At(static_cast<size_t>(index));
            } else if (auto v = std::dynamic_pointer_cast<IBonRecordArray>(value_)) {
                if (index >= v->Count()) return HRESULT_FROM_WIN32(ERROR_INVALID_INDEX);
                child = v->At(static_cast<size_t>(index));
            } else if (auto v = std::dynamic_pointer_cast<IBonScalarArray>(value_)) {
                if (index >= v->Count()) return HRESULT_FROM_WIN32(ERROR_INVALID_INDEX);
                child = v->At(static_cast<size_t>(index));
            } else return E_INVALIDARG;
            if (!child) return S_FALSE;
            *result = new ValueAdapter(std::move(child)); return S_OK;
        } catch (...) { return TranslateException(); }
    }
    HRESULT STDMETHODCALLTYPE GetSchema(IBonSchema** result) noexcept override {
        if (!result) return E_POINTER;
        *result = nullptr;
        try {
            std::shared_ptr<const BonSchema> schema;
            if (auto v = std::dynamic_pointer_cast<IBonRecord>(value_)) schema = v->Schema();
            else if (auto v = std::dynamic_pointer_cast<IBonRecordArray>(value_)) schema = v->Schema();
            else return E_INVALIDARG;
            *result = new SchemaAdapter(std::move(schema)); return S_OK;
        } catch (...) { return TranslateException(); }
    }
};

std::string_view MakeView(const char* text, uint64_t length) {
    if (length > (std::numeric_limits<size_t>::max)()) throw std::invalid_argument("text is too long");
    return text ? std::string_view(text, static_cast<size_t>(length)) : std::string_view{};
}

// The returned reference is valid while the caller holds the interface.
const std::shared_ptr<const BonSchema>& NativeSchema(IBonSchema* schema) {
    auto native = dynamic_cast<SchemaAdapter*>(schema);
    if (!native) throw std::invalid_argument("schema was not created by this library");
    return native->NativeSchema();
}

const BonValuePtr& NativeValue(IBonValue* value) {
    auto native = dynamic_cast<ValueAdapter*>(value);
    if (!native) throw std::invalid_argument("value was not created by this library");
    return native->NativeValue();
}

// Null elements stay null. Elements that are not a T are rejected.
template<class T> std::vector<std::shared_ptr<T>> NativeValues(IBonValue* const* values, uint64_t count) {
    if (count > (std::numeric_limits<size_t>::max)()) throw std::invalid_argument("too many values");
    std::vector<std::shared_ptr<T>> result;
    result.reserve(static_cast<size_t>(count));
    for (size_t i = 0; i < count; ++i) {
        std::shared_ptr<T> item;
        if (values[i]) {
            item = std::dynamic_pointer_cast<T>(NativeValue(values[i]));
            if (!item) throw std::invalid_argument("unexpected value type");
        }
        result.push_back(std::move(item));
    }
    return result;
}

// Undefined scalar types are rejected by the BonField and container factories.
std::optional<BonScalarType> NativeScalarType(int32_t type) {
    if (type == -1) return std::nullopt;
    return static_cast<BonScalarType>(type);
}

BonField NativeField(const FieldDefinition& definition) {
    std::string name(MakeView(definition.name, definition.nameLength));
    const auto type = NativeScalarType(definition.scalarType);
    const auto kind = static_cast<FieldKind>(definition.kind);
    const bool typeAllowed = kind == FieldKind::Scalar || kind == FieldKind::ScalarArray;
    const bool nestedRequired = kind == FieldKind::Record || kind == FieldKind::RecordArray;
    if ((type && !typeAllowed) || (!type && kind == FieldKind::Scalar)
        || nestedRequired != (definition.nested != nullptr)) {
        throw std::invalid_argument("inconsistent field definition");
    }
    switch (kind) {
    case FieldKind::Untyped: return BonField::Untyped(std::move(name));
    case FieldKind::Scalar: return BonField::Scalar(std::move(name), *type);
    case FieldKind::Record: return BonField::Record(std::move(name), NativeSchema(definition.nested));
    case FieldKind::RecordArray: return BonField::RecordArray(std::move(name), NativeSchema(definition.nested));
    case FieldKind::ScalarArray: return BonField::ScalarArray(std::move(name), type);
    }
    throw std::invalid_argument("undefined field kind");
}

BonWriterOptions NativeOptions(const WriterOptions* options) {
    BonWriterOptions result;
    if (!options) return result;
    result.indented = options->indented != 0;
    if (options->useCrLf) result.newLine = "\r\n";
    if (options->indentText) result.indentText = MakeView(options->indentText, options->indentTextLength);
    return result;
}

std::wstring WidePath(std::string_view path) {
    if (path.empty() || path.find('\0') != std::string_view::npos
        || path.size() > static_cast<size_t>((std::numeric_limits<int>::max)())) {
        throw std::invalid_argument("invalid path");
    }
    const int size = static_cast<int>(path.size());
    const int length = MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, path.data(), size, nullptr, 0);
    if (length <= 0) throw std::invalid_argument("path is not valid UTF-8");
    std::wstring result(static_cast<size_t>(length), L'\0');
    MultiByteToWideChar(CP_UTF8, MB_ERR_INVALID_CHARS, path.data(), size, result.data(), length);
    return result;
}

HRESULT SaveFile(const std::wstring& path, std::string_view text) noexcept {
    const HANDLE file = ::CreateFileW(path.c_str(), GENERIC_WRITE, FILE_SHARE_READ, nullptr,
        CREATE_ALWAYS, FILE_ATTRIBUTE_NORMAL, nullptr);
    if (file == INVALID_HANDLE_VALUE) return HRESULT_FROM_WIN32(::GetLastError());
    HRESULT result = S_OK;
    while (!text.empty()) {
        constexpr size_t maxChunk = size_t{1} << 30;
        const DWORD chunk = static_cast<DWORD>(text.size() < maxChunk ? text.size() : maxChunk);
        DWORD written = 0;
        if (!::WriteFile(file, text.data(), chunk, &written, nullptr)) {
            result = HRESULT_FROM_WIN32(::GetLastError());
            break;
        }
        if (!written) { result = HRESULT_FROM_WIN32(ERROR_WRITE_FAULT); break; }
        text.remove_prefix(written);
    }
    if (!::CloseHandle(file) && SUCCEEDED(result)) result = HRESULT_FROM_WIN32(::GetLastError());
    return result;
}

template<class Make> HRESULT CreateValue(IBonValue** result, Make&& make) noexcept {
    if (!result) return E_POINTER;
    *result = nullptr;
    try { *result = new ValueAdapter(make()); return S_OK; }
    catch (...) { return TranslateException(); }
}

class FactoryAdapter final : public RefObject<IBonFactory, IBonBuilder, IBonWriter> {
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id, void** output) noexcept override {
        if (!output) return E_POINTER;
        *output = nullptr;
        if (IsEqualGUID(id, IID_IUnknown) || IsEqualGUID(id, IID_IBonFactory)) {
            *output = static_cast<IBonFactory*>(this); AddRef(); return S_OK;
        }
        if (IsEqualGUID(id, IID_IBonBuilder)) {
            *output = static_cast<IBonBuilder*>(this); AddRef(); return S_OK;
        }
        if (IsEqualGUID(id, IID_IBonWriter)) {
            *output = static_cast<IBonWriter*>(this); AddRef(); return S_OK;
        }
        return E_NOINTERFACE;
    }
    HRESULT STDMETHODCALLTYPE Parse(const char* utf8, uint64_t length,
        IBonValue** result) noexcept override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!utf8 && length) return E_POINTER;
        if (length > (std::numeric_limits<size_t>::max)()) return E_INVALIDARG;
        try {
            const std::string_view text = utf8 ? std::string_view(utf8, static_cast<size_t>(length)) : std::string_view{};
            *result = new ValueAdapter(BonParser::Parse(text)); return S_OK;
        } catch (...) { return TranslateException(); }
    }
    HRESULT STDMETHODCALLTYPE Write(IBonValue* value, char* buffer,
        uint64_t capacity, uint64_t* length) noexcept override {
        if (!value || !length || (!buffer && capacity)) return E_POINTER;
        auto native = dynamic_cast<ValueAdapter*>(value);
        if (!native) return E_INVALIDARG;
        try { return CopyText(BonWriter::Write(*native->NativeValue()), buffer, capacity, length); }
        catch (...) { return TranslateException(); }
    }

    // IBonBuilder
    HRESULT STDMETHODCALLTYPE CreateBool(int32_t input, IBonValue** result) noexcept override {
        return CreateValue(result, [&] { return MakeBonBool(input != 0); });
    }
    HRESULT STDMETHODCALLTYPE CreateInt64(int64_t input, IBonValue** result) noexcept override {
        return CreateValue(result, [&] { return MakeBonLong(input); });
    }
    HRESULT STDMETHODCALLTYPE CreateUInt64(uint64_t input, IBonValue** result) noexcept override {
        return CreateValue(result, [&] { return MakeBonULong(input); });
    }
    HRESULT STDMETHODCALLTYPE CreateDouble(double input, IBonValue** result) noexcept override {
        return CreateValue(result, [&] { return MakeBonDouble(input); });
    }
    HRESULT STDMETHODCALLTYPE CreateString(const char* utf8, uint64_t length,
        IBonValue** result) noexcept override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!utf8 && length) return E_POINTER;
        return CreateValue(result, [&] { return MakeBonString(std::string(MakeView(utf8, length))); });
    }
    HRESULT STDMETHODCALLTYPE CreateSchema(const FieldDefinition* fields,
        uint64_t count, IBonSchema** result) noexcept override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!fields && count) return E_POINTER;
        for (uint64_t i = 0; i < count; ++i) {
            if (!fields[i].name && fields[i].nameLength) return E_POINTER;
        }
        try {
            std::vector<BonField> native;
            for (uint64_t i = 0; i < count; ++i) native.push_back(NativeField(fields[i]));
            *result = new SchemaAdapter(MakeBonSchema(std::move(native))); return S_OK;
        } catch (...) { return TranslateException(); }
    }
    HRESULT STDMETHODCALLTYPE CreateRecord(IBonSchema* schema, IBonValue* const* values,
        uint64_t count, IBonValue** result) noexcept override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!schema || (!values && count)) return E_POINTER;
        return CreateValue(result, [&] {
            return MakeBonRecord(NativeSchema(schema), NativeValues<Bon::IBonValue>(values, count)); });
    }
    HRESULT STDMETHODCALLTYPE CreateRecordArray(IBonSchema* schema, IBonValue* const* records,
        uint64_t count, IBonValue** result) noexcept override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!schema || (!records && count)) return E_POINTER;
        return CreateValue(result, [&] {
            return MakeBonRecordArray(NativeSchema(schema), NativeValues<IBonRecord>(records, count)); });
    }
    HRESULT STDMETHODCALLTYPE CreateScalarArray(int32_t elementType, IBonValue* const* values,
        uint64_t count, IBonValue** result) noexcept override {
        if (!result) return E_POINTER;
        *result = nullptr;
        if (!values && count) return E_POINTER;
        return CreateValue(result, [&] {
            return MakeBonScalarArray(NativeScalarType(elementType), NativeValues<IBonScalarValue>(values, count)); });
    }

    // IBonWriter
    HRESULT STDMETHODCALLTYPE Write(IBonValue* value, const WriterOptions* options,
        char* buffer, uint64_t capacity, uint64_t* length) noexcept override {
        if (!value || !length || (!buffer && capacity)) return E_POINTER;
        if (options && !options->indentText && options->indentTextLength) return E_POINTER;
        try {
            return CopyText(BonWriter::Write(*NativeValue(value), NativeOptions(options)), buffer, capacity, length);
        } catch (...) { return TranslateException(); }
    }
    HRESULT STDMETHODCALLTYPE WriteFile(IBonValue* value, const WriterOptions* options,
        const char* path, uint64_t pathLength) noexcept override {
        if (!value || !path) return E_POINTER;
        if (options && !options->indentText && options->indentTextLength) return E_POINTER;
        try {
            const auto widePath = WidePath(MakeView(path, pathLength));
            return SaveFile(widePath, BonWriter::Write(*NativeValue(value), NativeOptions(options)));
        } catch (...) { return TranslateException(); }
    }
};

} // namespace

extern "C" BON_API HRESULT STDMETHODCALLTYPE BonCreateFactory(IBonFactory** factory) noexcept {
    if (!factory) return E_POINTER;
    *factory = nullptr;
    try { *factory = new FactoryAdapter(); return S_OK; }
    catch (...) { return TranslateException(); }
}

} // namespace Bwerenzahca::Text::Bon::Abi
