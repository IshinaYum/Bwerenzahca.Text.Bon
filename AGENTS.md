# Bwerenzahca.Text.Bon 開発指針

## 目的と構成

- このリポジトリでは、同じテキストデータ形式を読み書きする C# と C++ のライブラリを開発する。
- `yumData.Managed/` は .NET 10 のクラスライブラリ、`yumData.Native/` は C++20 の DLL プロジェクトである。両者を独立して利用できるようにし、形式の解釈を一致させる。
- 公開 API、構文、エラーの扱いを変更するときは両実装への影響を確認する。片方だけを実装・変更する依頼でも、もう片方との差異を報告する。
- `yumData.Managed.Generator/` は C# 専用のソースジェネレーター（`netstandard2.0`）である。オブジェクトと BON の変換コードを `specs/sourceGenerate.md` に従って生成する。
  - Roslyn に読み込まれるため `netstandard2.0` を保ち、`yumData.Managed` を参照しない。属性やインターフェースの型は完全修飾名の文字列で特定する。
  - 属性・インターフェース・生成コードが呼ぶヘルパーは `yumData.Managed` 側に置く。ジェネレーターは生成と診断（ビルドエラー・警告）に専念する。
  - ジェネレーター DLL は `yumData.Managed` のパッケージの `analyzers/dotnet/cs` に同梱し、利用者は `yumData.Managed` だけを参照すればよい形にする。
  - 生成コードが書き出した BON は C++ 実装でも読めることを確認する。

## 作業と検証

- 変更前に対象ファイルと既存の規約を確認し、依頼範囲外の変更を避ける。
- 構文を実装・変更したら、基準例の読み取り、空欄を含む往復変換、不正入力、および両言語間の相互運用を確認する。テストは仕様上の振る舞いを検証し、実装の内部構造をなぞるだけにしない。
- C# は対象プロジェクトを `dotnet build yumData.Managed/yumData.Managed.csproj` でビルドする。C++ は利用可能な Visual Studio/MSBuild 環境で `yumData.Native/yumData.Native.vcxproj` をビルドする。ジェネレーターは `dotnet build yumData.Managed.Generator/yumData.Managed.Generator.csproj` でビルドする。生成コードの実行時の振る舞いは `test/test.Managed` で、診断（ビルドエラー・警告）と生成コードのコンパイル可否は `test/test.Managed.Generator` でソース文字列にジェネレーターを実行して検証する。実行できなかった検証は理由とともに報告する。
- 既存の改行・文字コード・プロジェクト設定を尊重する。新規ファイルは原則 UTF-8 とし、既存ファイルの無関係な整形を避ける。
- 作業報告は日本語で、変更内容、検証結果、未確定の仕様や残る制約を簡潔に記す。

## フォルダ構成

```
yumData
+-- examples
|   +-- data         サンプルデータ (*.bon)
+-- specs            仕様書
+-- yumData.Managed  C#用ライブラリプロジェクト
+-- yumData.Managed.Generator  C#用ソースジェネレータープロジェクト
+-- yumData.Native   C++用ライブラリプロジェクト 
+-- headers          C++用公開ヘッダ
+-- test        
    +-- test.Managed C#用テストプロジェクト
    +-- test.Managed.Generator  C#用ソースジェネレーターのテストプロジェクト
    +-- test.Native  C++用テストプロジェクト
```
