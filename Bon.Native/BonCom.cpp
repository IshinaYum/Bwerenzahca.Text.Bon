#include "pch.h"
#include "BonCom.h"
#include "BonParser.h"
#include "BonWriter.h"
#include <atomic>
#include <cstring>
#include <limits>
#include <new>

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

template<class T> class RefObject : public T {
    std::atomic<ULONG> refs_{1};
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

class FactoryAdapter final : public RefObject<IBonFactory> {
public:
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID id, void** output) noexcept override {
        if (!output) return E_POINTER;
        *output = nullptr;
        if (IsEqualGUID(id, IID_IUnknown) || IsEqualGUID(id, IID_IBonFactory)) {
            *output = static_cast<IBonFactory*>(this); AddRef(); return S_OK;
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
};

} // namespace

extern "C" BON_API HRESULT STDMETHODCALLTYPE BonCreateFactory(IBonFactory** factory) noexcept {
    if (!factory) return E_POINTER;
    *factory = nullptr;
    try { *factory = new FactoryAdapter(); return S_OK; }
    catch (...) { return TranslateException(); }
}

} // namespace Bwerenzahca::Text::Bon::Abi
