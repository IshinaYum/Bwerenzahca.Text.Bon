#pragma once

// Registration-free COM-style ABI. All strings are UTF-8 byte sequences.
#include <Unknwn.h>
#include <stdint.h>
#include "BonExport.h"

namespace Bwerenzahca::Text::Bon::Abi {

// Interface IDs are permanent. Add a new interface ID instead of changing a vtable.
inline constexpr GUID IID_IBonFactory = {0x8bb4c648,0x3490,0x4d97,{0x94,0x4e,0x86,0x85,0x88,0x4c,0x85,0x61}};
inline constexpr GUID IID_IBonValue = {0xb724731d,0x6daa,0x46e7,{0x84,0x3a,0x62,0x84,0x3b,0xa9,0x10,0x77}};
inline constexpr GUID IID_IBonSchema = {0xa640b302,0x9e5d,0x47f0,{0x8a,0x33,0xe8,0x1d,0x55,0xee,0x25,0xb2}};
inline constexpr GUID IID_IBonBuilder = {0x2a0fb86b,0xfca3,0x4a31,{0x80,0x9b,0xe0,0xed,0x5b,0x73,0xf7,0x71}};
inline constexpr GUID IID_IBonWriter = {0x44df6f63,0xae20,0x4a88,{0x88,0xd1,0x16,0x98,0xef,0x10,0xc4,0xc6}};

// Matches BonType. Never renumber these values.
enum class ValueType : int32_t { Bool=0, Int=1, UInt=2, Float=3, String=4,
    Record=5, RecordArray=6, ScalarArray=7 };

// Matches BonFieldKind. Never renumber these values.
enum class FieldKind : int32_t { Untyped=0, Scalar=1, Record=2, RecordArray=3, ScalarArray=4 };

struct IBonSchema : IUnknown {
    virtual HRESULT STDMETHODCALLTYPE GetCount(uint64_t* count) noexcept = 0;
    // Index is zero based. *length includes no terminating NUL.
    // A null buffer with capacity zero queries the required byte count.
    virtual HRESULT STDMETHODCALLTYPE GetFieldName(uint64_t index, char* buffer,
        uint64_t capacity, uint64_t* length) noexcept = 0;
    // kind matches BonFieldKind; scalarType is -1 when absent.
    virtual HRESULT STDMETHODCALLTYPE GetFieldInfo(uint64_t index, int32_t* kind,
        int32_t* scalarType, IBonSchema** nested) noexcept = 0;
};

struct IBonValue : IUnknown {
    virtual HRESULT STDMETHODCALLTYPE GetType(int32_t* type) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE GetBool(int32_t* value) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE GetInt64(int64_t* value) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE GetUInt64(uint64_t* value) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE GetDouble(double* value) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE GetString(char* buffer, uint64_t capacity,
        uint64_t* length) noexcept = 0;
    // Record and array values support GetCount/GetAt. Empty fields return S_FALSE
    // and a null output. Every non-null output has one owned reference.
    virtual HRESULT STDMETHODCALLTYPE GetCount(uint64_t* count) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE GetAt(uint64_t index, IBonValue** value) noexcept = 0;
    // Only record and record-array values have a schema.
    virtual HRESULT STDMETHODCALLTYPE GetSchema(IBonSchema** schema) noexcept = 0;
};

struct IBonFactory : IUnknown {
    virtual HRESULT STDMETHODCALLTYPE Parse(const char* utf8, uint64_t length,
        IBonValue** value) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE Write(IBonValue* value, char* buffer,
        uint64_t capacity, uint64_t* length) noexcept = 0;
};

// Input for IBonBuilder::CreateSchema. The layout is permanent.
struct FieldDefinition {
    const char* name;      // UTF-8, not necessarily NUL terminated.
    uint64_t nameLength;
    int32_t kind;          // FieldKind
    // Bool..String of ValueType. Required for Scalar, optional (-1) for
    // ScalarArray, and must be -1 for the other kinds.
    int32_t scalarType;
    // Required for Record and RecordArray, and must be null for the other kinds.
    IBonSchema* nested;
};

// Creates values and schemas. Obtain it from IBonFactory with QueryInterface.
// Pointer arguments are borrowed; the caller keeps its references and may release
// them after the call. Schemas and values must come from this library.
// Mismatched types, schemas or counts return E_INVALIDARG.
struct IBonBuilder : IUnknown {
    virtual HRESULT STDMETHODCALLTYPE CreateBool(int32_t input, IBonValue** value) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE CreateInt64(int64_t input, IBonValue** value) noexcept = 0;
    // Can only be written where the schema or array has the UInt annotation.
    virtual HRESULT STDMETHODCALLTYPE CreateUInt64(uint64_t input, IBonValue** value) noexcept = 0;
    // NaN and infinities are rejected when written.
    virtual HRESULT STDMETHODCALLTYPE CreateDouble(double input, IBonValue** value) noexcept = 0;
    // Malformed UTF-8 and embedded NUL are rejected when written.
    virtual HRESULT STDMETHODCALLTYPE CreateString(const char* utf8, uint64_t length,
        IBonValue** value) noexcept = 0;
    virtual HRESULT STDMETHODCALLTYPE CreateSchema(const FieldDefinition* fields,
        uint64_t count, IBonSchema** schema) noexcept = 0;
    // Values are in schema order. A null element is an empty field, and so are
    // the fields after the last value.
    virtual HRESULT STDMETHODCALLTYPE CreateRecord(IBonSchema* schema,
        IBonValue* const* values, uint64_t count, IBonValue** value) noexcept = 0;
    // Every element must be a non-null record with the same schema.
    virtual HRESULT STDMETHODCALLTYPE CreateRecordArray(IBonSchema* schema,
        IBonValue* const* records, uint64_t count, IBonValue** value) noexcept = 0;
    // elementType is Bool..String of ValueType, or -1 for no annotation.
    // A null element is an empty element.
    virtual HRESULT STDMETHODCALLTYPE CreateScalarArray(int32_t elementType,
        IBonValue* const* values, uint64_t count, IBonValue** value) noexcept = 0;
};

// Output settings for IBonWriter. The layout is permanent.
struct WriterOptions {
    int32_t indented;          // Nonzero writes line breaks and indentation.
    int32_t useCrLf;           // Nonzero uses CRLF instead of LF when indented.
    const char* indentText;    // One indent level (U+0001-U+0020). Null means a tab.
    uint64_t indentTextLength; // Must be zero when indentText is null.
};

// Writes a record or record array. Obtain it from IBonFactory with QueryInterface.
// Null options mean the compact single-line format. Values that cannot be written
// return E_INVALIDARG.
struct IBonWriter : IUnknown {
    // Same buffer protocol as IBonFactory::Write.
    virtual HRESULT STDMETHODCALLTYPE Write(IBonValue* value, const WriterOptions* options,
        char* buffer, uint64_t capacity, uint64_t* length) noexcept = 0;
    // Writes UTF-8 without a BOM and overwrites an existing file. The path is UTF-8.
    // The file is not touched when the value or options are invalid. I/O failures
    // return the HRESULT form of the Win32 error.
    virtual HRESULT STDMETHODCALLTYPE WriteFile(IBonValue* value, const WriterOptions* options,
        const char* path, uint64_t pathLength) noexcept = 0;
};

// Call through GetProcAddress or link against the import library. No COM
// registration or CoInitialize is required. Release the returned reference.
extern "C" BON_API HRESULT STDMETHODCALLTYPE BonCreateFactory(IBonFactory** factory) noexcept;

} // namespace Bwerenzahca::Text::Bon::Abi
