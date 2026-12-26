# 生成メソッド

- static T FromBon(IBonValue);  // IFromBon から継承
- void SerializeBon(Stream outStream, bool withSchema, BonWriterOptions? options = null);  // ISerializableBon から継承
- BonRecord ToBon(BonSchema? schema);  // IToBon から継承
- BonSchema MakeBonSchema();  // IToBon から継承
- string ToBonString(bool withSchema, BonWriterOptions? options = null);

※ SerializeBon および ToBonString は`BonWriter`を使用せず、書き出しヘルパー`BonEmitter`で直接ストリーム/文字列に出力する（書式の規則は`BonWriter`と共通）
※ withSchema=trueのときはスキーマと一緒に出力する。withSchema=falseはスキーマは出力しない（既に親で出力されている想定）
※ SerializeBon はUTF-8（BOMなし）で書き、ストリームは閉じない

## 出力オプション（`BonWriterOptions`）

- options が null のときは既定値を使う。既定はインデントなし・改行なし（1行）で、事前検査なし
- `Indented` が true なら整形する。インデント文字列は `IndentText`（既定はタブ）、改行は `NewLine`（`"\n"` または `"\r\n"`、既定は `"\n"`）
- NaN・無限大の小数、U+0000 や対になっていないサロゲートを含む文字列は書き出せず、`ArgumentException` を投げる
- `ValidateBeforeWrite` が true なら、SerializeBon はストリームに書く前に値全体を検査し、書き出せない値があればストリームに何も書かずに例外を投げる。false（既定）なら検査せずに書き始め、書き出せない値に出会った時点で例外を投げる（それまでの内容はストリームに残る）
- ToBonString は例外のとき文字列を返さないため、`ValidateBeforeWrite` は影響しない


# 読み込み・書き出し共通ルール

- `DataMemberAttribute`が付いているフィールド・プロパティ、あるいは`IgnoreDataMemberAttribute`が付いていないpublicフィールド・プロパティを対象とする
- `DataMemberAttribute`と`IgnoreDataMemberAttribute`の両方が一つのメンバについている場合はエラー
- フィールド名およびプロパティ名をそのままBONフィールド名にする（属性で変更可能）
- オブジェクトの対象フィールドおよびプロパティにBONフィールド名に使用できない文字が含まれている場合はアンダースコア`_`に変換
- 変換した結果や、継承元と重複するなど、BONフィールド名が重複してしまう場合はエラー（識別ルールを用いた名前変換はしない）
- Listと配列はBONでは区別されなく配列になる
- 真偽値、整数値、浮動小数値、文字列、書き出しに定義されている日付・時刻、GuidのListもしくは配列はBONスカラー配列として扱う
- IDictionaryは{key, value}のレコードの配列になる

# オブジェクトのBON書き出し

- 継承元のprivateメンバは出力しない
- フィールドの出力順は『継承元が先』以外の定めは無い
- メンバーに無いフィールドを出力するような機能は無い
- `DateOnly`型は"yyyy-MM-dd"で文字列に変換
- `TimeOnly`型は"HH:mm:ss.fffffff"で文字列に変換
- `DateTime`型は"yyyy-MM-dd'T'HH:mm:ss.fffffff"で文字列に変換
- `DateTimeOffset`型は"yyyy-MM-dd'T'HH:mm:ss.fffffffzzz"で文字列に変換
- `Guid`型は"D"で文字列に変換
- `IDictionary`は単にforeachで出力する
- readonlyフィールドなどの「読み込めないメンバ」でもIgnoreDataMemberAttributeが付いていない限り出力する

# BONからのオブジェクト読み込み

- オブジェクトに存在しないBONフィールドは無視する（エラーにならない）
- オブジェクトに存在するがBONスキーマに見つからない場合は特に何もしない（コンストラクタで設定されたデフォルト値となる想定）
- `DateOnly`型は"yyyy-MM-dd"のみを変換して読み込み、その他の形式は例外を投げる（ただし、空文字列,nullの場合はnullになる）
- `TimeOnly`型は"HH:mm:ss"もしくは"HH:mm:ss.fffffff"を変換して読み込み、その他の形式は例外を投げる（ただし、空文字列,nullの場合はnullになる）
- `DateTime`型は"yyyy-MM-dd"もしくは"yyyy-MM-dd'T'HH:mm:ss.fffffff"を変換して読み込み（DateTime.KindはUnspecified）、その他の形式は例外を投げる（ただし、空文字列,nullの場合はnullになる）※日付部のみ指定の場合は時分秒はゼロとなる
- `DateTimeOffset`型は"yyyy-MM-dd"もしくは"yyyy-MM-dd'T'HH:mm:ss.fffffffzzz"を変換して読み込み、その他の形式は例外を投げる（ただし、空文字列,nullの場合はnullになる）※日付部のみ指定の場合は時分秒はゼロとなる。Offsetはローカルシステムの現在のタイムゾーンから設定
- `int`,`long`,`short`型はBonIntもしくはBonLongから読み込む
- `uint`,`ulong`,`ushort`型はBonULong、BonInt、BonLongから読み込む
- `float`,`double`型はBonDoubleからのみ読み込む
- `decimal`型はBonInt、BonLong、BonDoubleから読み込める
- `bool`型はBonBoolからのみ読み込む
- 整数型・浮動小数型がオーバーフローしたら例外を投げる
- オブジェクトメンバの型とBONフィールドの型が変換不能の場合は例外を投げる
- クラス内での定義順と、スキーマの定義順は問わずに読み込める
- null不可のフィールド・プロパティにnullが読み込まれてしまう場合はArgumentNullException例外を投げる
- IDictionaryで重複キーがあった場合は例外を投げる
- オブジェクトメンバへの値のセットの優先度は①デフォルトコンストラクタ、②メンバへの代入。readonly、getのみプロパティなどは単に読み込まない（エラーにはならない）

# 属性

## クラスに付ける属性

### `ToBonAttribute`

- この属性を指定するクラスはpartialである必要がある
- クラスに付けるとBONに出力メソッドを生成する。生成するメソッドは以下のプロパティで制御できる。

プロパティ | default | 出力メソッド | 継承クラス
----------|---------|-------------|----------
`GenSerializeBon` | true | void SerializeBon(Stream outStream, bool withSchema, BonWriterOptions? options = null); | `Bwerenzahca.Text.Bon.ISerializableBon`
`GenToBon` | false | BonRecord ToBon(BonSchema? schema); BonSchema MakeBonSchema(); | `Bwerenzahca.Text.Bon.IToBon`
`GenToBonString` | false | string ToBonString(bool withSchema, BonWriterOptions? options = null); | 特になし

### `FromBonAttribute`

- この属性を指定するクラスはpartialである必要がある
- クラスに付けるとBONから読み込むメソッドを生成する。
- クラスは`Bwerenzahca.Text.Bon.IFromBon`を継承する。


## フィールド・プロパティに付ける属性

- `System.Runtime.Serialization.DataMemberAttribute` public以外のフィールド・プロパティに付けることで入出力対象とすることができる。また、Name を使用可能（出力する・読み込むBONのフィールド名を指定できる）。Orderは使用不可。※ DataMember.Nameに使用不可文字が指定された場合はエラー（ビルドエラーにできるのが望ましい）
- `System.Runtime.Serialization.IgnoreDataMemberAttribute` publicなフィールド・プロパティに付けることでBON入出力の対象外とする