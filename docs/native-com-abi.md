# 登録不要の COM 形式 API

`headers/BonCom.h` は Windows 向けの ABI 境界です。`BonCreateFactory` を
`Bon.Native.lib` でリンクするか、`LoadLibrary` / `GetProcAddress` で取得します。
COM 登録と `CoInitialize` は不要です。公開インターフェースは `IUnknown` と同じ
`QueryInterface`、`AddRef`、`Release` の規約を使います。

```cpp
#include "BonCom.h"
using namespace Bwerenzahca::Text::Bon::Abi;

IBonFactory* factory = nullptr;
if (FAILED(BonCreateFactory(&factory))) return;
IBonValue* value = nullptr;
const char text[] = "<id@I>{1}";
if (SUCCEEDED(factory->Parse(text, sizeof(text) - 1, &value))) {
    // value can be queried with GetType, GetSchema, GetAt, etc.
    value->Release();
}
factory->Release();
```

- 入出力文字列は UTF-8 のバイト列です。長さは終端 NUL を含みません。
- `GetString`、`GetFieldName`、`Write` は `nullptr, 0` で必要な長さを取得し、
  `HRESULT_FROM_WIN32(ERROR_INSUFFICIENT_BUFFER)` を返します。呼び出し側で
  バッファを確保して再実行してください。
- `GetAt` は空欄で `S_FALSE` と `nullptr` を返します。成功時の非 null
  インターフェースは独立した参照を持つため、呼び出し側が `Release` します。
- 異なるコンパイラーを使う側では従来の `BonParser.h` などの C++ API を
  DLL 境界として使用せず、このヘッダーだけを利用してください。
- インターフェースのメソッド順や意味は変更しません。機能追加時には新しい
  IID を持つインターフェースを定義し、`QueryInterface` で提供します。

## 値の生成と書き出し

`IBonFactory` から `QueryInterface` で次のインターフェースを取得します。

- `IBonBuilder`: スカラー値、スキーマ、レコード、レコード配列、スカラー配列を生成します。
- `IBonWriter`: 整形設定を指定して、バッファまたはファイルへ書き出します。

```cpp
IBonBuilder* builder = nullptr;
IBonWriter* writer = nullptr;
factory->QueryInterface(IID_IBonBuilder, reinterpret_cast<void**>(&builder));
factory->QueryInterface(IID_IBonWriter, reinterpret_cast<void**>(&writer));

const FieldDefinition fields[] = {
    { "id", 2, static_cast<int32_t>(FieldKind::Scalar), static_cast<int32_t>(ValueType::Int), nullptr },
    { "name", 4, static_cast<int32_t>(FieldKind::Untyped), -1, nullptr },
};
IBonSchema* schema = nullptr;
builder->CreateSchema(fields, 2, &schema);

IBonValue* values[2]{};
builder->CreateInt64(1, &values[0]);
builder->CreateString("Bob", 3, &values[1]);
IBonValue* record = nullptr;
builder->CreateRecord(schema, values, 2, &record);

const char path[] = "out.bon";
writer->WriteFile(record, nullptr, path, sizeof(path) - 1); // <id@I,name>{1,"Bob"}

record->Release();
values[1]->Release();
values[0]->Release();
schema->Release();
writer->Release();
builder->Release();
```

上の例では `HRESULT` の確認を省略しています。

- 引数で渡したインターフェースの参照は呼び出し側が持ち続けます。呼び出し後に
  `Release` しても、生成済みの値には影響しません。
- 値の配列では `nullptr` が空欄を表します。レコードの値がフィールド数より
  少なければ、残りは空欄になります。レコード配列の要素に `nullptr` は使えません。
- 型、スキーマ、個数の不一致は生成時に `E_INVALIDARG` になります。NaN・無限大、
  U+0000 や不正な UTF-8 を含む文字列は、書き出し時に `E_INVALIDARG` になります。
- 書き出せるのはレコードとレコード配列だけです。
- `WriterOptions` が `nullptr` なら空白を入れず1行で書きます。`indentText` が
  `nullptr` ならタブを使います。
- `WriteFile` のパスは UTF-8 です。BOM なしで書き、既存のファイルは上書きします。
  値や設定が不正ならファイルに触れません。入出力の失敗は Win32 エラーを
  `HRESULT` に変換して返します。
- スキーマと値には、このライブラリが返したものだけを渡してください。

現在の ABI はパース、値とスキーマの参照・生成、BON への書き出しに対応します。
構文エラーの BON コード・位置情報の取得は未提供です。
