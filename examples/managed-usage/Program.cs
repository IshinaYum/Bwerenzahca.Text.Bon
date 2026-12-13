using Bon.UsageExample;

// README.md に載せているコード例を順に実行する
Console.WriteLine("== オブジェクトを読み書きする");
ObjectExample.Run();
Console.WriteLine();
Console.WriteLine("== 配列のファイルを1件ずつオブジェクトに変換する");
ArrayExample.Run();
Console.WriteLine();
Console.WriteLine("== 生成するメソッドを選ぶ");
MethodExample.Run();
Console.WriteLine();
Console.WriteLine("== 対象のメンバーと名前を変える");
MemberExample.Run();
Console.WriteLine();
Console.WriteLine("== クラスを定義せずに読む");
ValueExample.Run();
Console.WriteLine();
Console.WriteLine("== 値を組み立てて書き出す");
WriterExample.Run();
Console.WriteLine();
Console.WriteLine("== エラーを処理する");
ErrorExample.Run();
Console.WriteLine();
