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

現在の ABI はパース、値とスキーマの参照、BON への書き出しに対応します。
値の直接生成と、構文エラーの BON コード・位置情報の取得は未提供です。
