# Bwerenzahca.Text.Bon

BON（Bwerenzahca Object Notation）形式のテキストデータを読み書きするライブラリです。C# 版と C++ 版があり、同じ形式を扱えます。

BON は、フィールド名を先頭の「スキーマ」に一度だけ書き、データには値だけを並べる形式です。同じ構造のデータが続くとき、フィールド名を繰り返さずに済みます。

```
#{ 注文データ }#
<id@I, customer@S, paid@B, items[code@S, price@I]> [
  {1, "Alice", t, [{"A-01", 1980} {"B-07", 598}]}
  {2, "札幌商店", f, []}
]
```

## インストール（C#）

.NET 10 以降が必要です。

```powershell
dotnet add package Bwerenzahca.Text.Bon
```

変換コードを生成するソースジェネレーターも含まれているので、ほかのパッケージは不要です。

## C# の使い方

この章のコード例は、[examples/managed-usage](https://github.com/IshinaYum/Bwerenzahca.Text.Bon/tree/main/examples/managed-usage) にまとめてあり、そのまま実行できます。

### オブジェクトを読み書きする

`partial` クラスに `[ToBon]`（書き出し）と `[FromBon]`（読み込み）を付けると、変換コードがビルド時に生成されます。

```csharp
using Bwerenzahca.Text.Bon;

var order = new Order {
    Id = 1,
    Customer = "Alice",
    Items = [new Item { Code = "A-01", Price = 1980 }],
};

var path = "order.bon";

// 書き出し
using (var output = File.Create(path)) {
    order.SerializeBon(output, withSchema: true);
}

// 読み込み
var loaded = Order.FromBon(BonParser.ParseFile(path));
Console.WriteLine($"{loaded.Customer}: {loaded.Items[0].Price}");

[ToBon, FromBon]
public partial class Order {
    public int Id { get; set; }
    public string Customer { get; set; } = "";
    public string? Note { get; set; }
    public List<Item> Items { get; set; } = [];
}

[ToBon, FromBon]
public partial class Item {
    public string Code { get; set; } = "";
    public int Price { get; set; }
}
```

`order.bon` の内容は次のようになります。

```
<Id@I,Customer@S,Note@S,Items[Code@S,Price@I]>{1,"Alice",,[{"A-01",1980}]}
```

- メンバーの型に使う自作のクラスにも、同じ属性が必要です。
- `withSchema: false` にすると、スキーマを書かずに値だけを書き出します。単独のファイルとして読み込むにはスキーマが必要なので、通常は `true` を指定します。
- `FromBon` が受け取るのはレコード1つです。トップレベルが配列のファイルは、次のように1件ずつ変換します。

```csharp
using Bwerenzahca.Text.Bon;

var value = BonParser.Parse("""<Name@S, Age@I> [ {"Alice", 30} {"Bob", 25} ]""");
List<Person> people = ((BonRecordArray)value).Select(Person.FromBon).ToList();
Console.WriteLine(people.Count);

[FromBon]
public partial class Person {
    public string Name { get; set; } = "";
    public int Age { get; set; }
}
```

#### 生成するメソッドを選ぶ

`[ToBon]` で生成するメソッドは、プロパティで選べます。

| プロパティ | 既定値 | 生成されるメソッド |
|---|---|---|
| `GenSerializeBon` | `true` | `SerializeBon`（ストリームに書き出す） |
| `GenToBonString` | `false` | `ToBonString`（文字列にする） |
| `GenToBon` | `false` | `ToBon`（`BonRecord` に変換する）、`MakeBonSchema` |

```csharp
using Bwerenzahca.Text.Bon;

var point = new Point { X = 1, Y = 2 };
Console.WriteLine(point.ToBonString(withSchema: true));  // <X@I,Y@I>{1,2}

[ToBon(GenToBonString = true)]
public partial class Point {
    public int X { get; set; }
    public int Y { get; set; }
}
```

#### 対象のメンバーと名前を変える

既定では `public` なフィールドとプロパティが対象です。`System.Runtime.Serialization` の属性で変更できます。

```csharp
using System.Runtime.Serialization;
using Bwerenzahca.Text.Bon;

var user = new User { Name = "Alice", Password = "secret" };
Console.WriteLine(user.ToBonString(withSchema: true));  // <user_name@S>{"Alice"}

[ToBon(GenToBonString = true), FromBon]
public partial class User {
    [DataMember(Name = "user_name")]  // BON でのフィールド名を指定する
    public string Name { get; set; } = "";

    [IgnoreDataMember]                // 対象から外す
    public string Password { get; set; } = "";
}
```

`public` でないメンバーも、`[DataMember]` を付けると対象になります。

#### 使える型

| C# の型 | BON での表現 |
|---|---|
| `bool` | 論理値（`B`） |
| `sbyte`、`short`、`int`、`long` | 整数（`I`） |
| `byte`、`ushort`、`uint`、`ulong` | 符号なし整数（`U`） |
| `float`、`double`、`decimal` | 小数（`F`） |
| `string`、`enum`、`Guid`、`DateOnly`、`TimeOnly`、`DateTime`、`DateTimeOffset` | 文字列（`S`） |
| 配列、`List<T>` など | 配列 |
| `Dictionary<TKey, TValue>` など | `key` と `value` を持つレコードの配列 |
| 属性を付けたクラス | レコード |

- `decimal` は倍精度浮動小数点数を経由して書き出すため、桁数の多い値は丸められます。
- 対応していない型を使うと、ビルドエラーになります。

#### 読み込みのルール

- フィールドは名前で対応付けるので、順序は問いません。
- クラスにないフィールドは無視します。BON にないメンバーは既定値のままです。
- null を許容しないメンバーに空欄を読み込むと、`ArgumentNullException` が発生します。
- 型が合わない値は変換せず、例外が発生します。

### クラスを定義せずに読む

`BonParser` が返す値を直接たどれます。

```csharp
using Bwerenzahca.Text.Bon;

var orders = (BonRecordArray)BonParser.Parse("""
    <id@I, customer@S, tags[@S]> [
      {1, "Alice", [{"new"} {"gift"}]}
      {2, , []}
    ]
    """);

foreach (var order in orders) {
    var id = ((IBonScalarValue)order["id"]!).ToInt();
    var customer = (order["customer"] as IBonScalarValue)?.ToStr() ?? "（空欄）";
    var tags = (BonScalarArray)order["tags"]!;
    Console.WriteLine($"{id}: {customer}, タグ {tags.Count} 件");
}
```

| BON の値 | C# の型 |
|---|---|
| レコード | `BonRecord`（名前または位置で値を取り出す） |
| レコードの配列 | `BonRecordArray` |
| スカラー値の配列 | `BonScalarArray` |
| 論理値、数値、文字列 | `IBonScalarValue`（`ToInt()`、`ToStr()` などで取り出す） |
| 空欄 | `null` |

`BonParser` は、文字列のほかに UTF-8 のバイト列、`Stream`、`TextReader`、ファイル（`ParseFile`）も読めます。

### 値を組み立てて書き出す

```csharp
using Bwerenzahca.Text.Bon;

var schema = new BonSchema(
    BonField.Scalar("name", BonScalarType.String),
    BonField.Scalar("age", BonScalarType.Int));

var people = new BonRecordArray(schema,
    new BonRecord(schema, new BonString("Alice"), new BonInt(30)),
    new BonRecord(schema, new BonString("Bob"), null));  // null は空欄になる

Console.WriteLine(BonWriter.Write(people, new BonWriterOptions { Indented = true }));
```

出力:

```
<name@S, age@I>[
	{"Alice", 30}
	{"Bob"}
]
```

ファイルには `BonWriter.WriteFile`、ストリームには `BonWriter.Write(stream, value)` で書き出せます。

### 出力の設定

`BonWriterOptions` は、`BonWriter` と、生成された `SerializeBon`・`ToBonString` のどちらにも渡せます。

| プロパティ | 既定値 | 内容 |
|---|---|---|
| `Indented` | `false` | 改行とインデントを入れて整形する |
| `IndentText` | タブ | 整形時のインデント1段分の文字列 |
| `NewLine` | `"\n"` | 整形時の改行（`"\n"` または `"\r\n"`） |
| `ValidateBeforeWrite` | `false` | `SerializeBon` で、書き出せない値がないか先に全体を検査する |

NaN や無限大、U+0000 を含む文字列などは書き出せず、`ArgumentException` が発生します。`SerializeBon` は既定では書きながら検査するので、例外が発生すると途中までの内容がストリームに残ります。残したくない場合は `ValidateBeforeWrite` を `true` にしてください。

### エラーを処理する

BON として正しくないデータを読むと、`BonFormatException` が発生します。1か所でも誤りがあれば、全体が読み込めません。

```csharp
using Bwerenzahca.Text.Bon;

try {
    BonParser.Parse("""<id@I>{"1"}""");
} catch (BonFormatException e) {
    Console.WriteLine($"{e.Code} {e.Line} 行 {e.Column} 列");  // BON022 1 行 8 列
}
```

エラーコードの一覧は [specs/errors.md](https://github.com/IshinaYum/Bwerenzahca.Text.Bon/blob/main/specs/errors.md) にあります。

## BON の書き方

| 書き方 | 意味 |
|---|---|
| `<a, b>` | スキーマ。ファイルの先頭に必ず書く |
| `a@I` | 型の指定。`B` 論理値、`I` 整数、`U` 符号なし整数、`F` 小数、`S` 文字列（省略可） |
| `a<x, y>` | 値がレコードのフィールド |
| `a[x, y]` | 値がレコードの配列のフィールド |
| `a[@I]` | 値がスカラー値の配列のフィールド |
| `{1, "x"}` | レコード。値をスキーマの順に並べる |
| `[{1} {2}]` | 配列。要素は `{ }` で囲み、間に `,` は書かない |
| `{1, , 3}` | 2番目の値が空欄（null）。末尾の空欄は省略できる |
| `t`、`f` | 論理値。`true`、`false`、`真`、`偽` とも書ける |
| `"say ""hi"""` | 文字列。`"` は2つ重ねて書く。改行もそのまま書ける |
| `#{ ... }#` | コメント |

- 文字コードは UTF-8、拡張子は `.bon` です。
- 整数と小数は区別されます。`@F` のフィールドには `24` ではなく `24.0` と書きます。

詳しい仕様は [specs/main.md](https://github.com/IshinaYum/Bwerenzahca.Text.Bon/blob/main/specs/main.md)、サンプルデータは [examples/data](https://github.com/IshinaYum/Bwerenzahca.Text.Bon/tree/main/examples/data) にあります。

## C++ 版

C++ 版は NuGet パッケージに含まれません。[リポジトリ](https://github.com/IshinaYum/Bwerenzahca.Text.Bon)の `Bon.Native/Bon.Native.vcxproj` を Visual Studio でビルドし、次のように利用します。C++20 が必要です。

1. `headers` フォルダーをインクルードパスに追加する
2. `Bon.Native.vcxproj` をプロジェクト参照に追加する（または `Bon.Native.lib` をリンクする）
3. `Bon.Native.dll` を実行ファイルと同じフォルダーに置く

```cpp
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
```

このコード例のプロジェクトは [examples/native-usage](https://github.com/IshinaYum/Bwerenzahca.Text.Bon/tree/main/examples/native-usage) にあります。

空欄は `nullptr` になります。文字列は UTF-8 で扱います。オブジェクトとの変換コードを生成する機能は C# 版だけにあります。

## ライセンス

[Apache License 2.0](https://www.apache.org/licenses/LICENSE-2.0)
