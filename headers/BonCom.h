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

// Matches BonType. Never renumber these values.
enum class ValueType : int32_t { Bool=0, Int=1, UInt=2, Float=3, String=4,
    Record=5, RecordArray=6, ScalarArray=7 };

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

// Call through GetProcAddress or link against the import library. No COM
// registration or CoInitialize is required. Release the returned reference.
extern "C" BON_API HRESULT STDMETHODCALLTYPE BonCreateFactory(IBonFactory** factory) noexcept;

} // namespace Bwerenzahca::Text::Bon::Abi
