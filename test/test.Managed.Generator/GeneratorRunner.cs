using System.Collections.Immutable;
using Bwerenzahca.Text.Bon;
using Bwerenzahca.Text.Bon.Generator;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace test.Managed.Generator;

/// <summary>
/// テスト用のソースコードをコンパイルし、<see cref="BonGenerator"/> を実行した結果。
/// </summary>
/// <param name="GeneratorDiagnostics">ジェネレーターが報告した診断</param>
/// <param name="OutputCompilation">生成コードを加えたコンパイル</param>
/// <param name="GeneratedSources">生成されたソース（ヒント名と本文）</param>
internal sealed record GeneratorResult(
	ImmutableArray<Diagnostic> GeneratorDiagnostics,
	Compilation OutputCompilation,
	ImmutableArray<(string HintName, string Source)> GeneratedSources) {

	/// <summary>生成コードを含めたコンパイル全体のエラー。</summary>
	public IEnumerable<Diagnostic> CompilationErrors
		=> OutputCompilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);
}

/// <summary>
/// ソースコードの文字列に対して <see cref="BonGenerator"/> を実行する。
/// </summary>
internal static class GeneratorRunner {

	// テストを実行しているランタイムのアセンブリと、本体ライブラリを参照に使う。
	private static readonly ImmutableArray<MetadataReference> References =
		((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
			.Split(Path.PathSeparator)
			.Append(typeof(IBonValue).Assembly.Location)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.Select(path => (MetadataReference)MetadataReference.CreateFromFile(path))
			.ToImmutableArray();

	public static GeneratorResult Run(params string[] sources) {
		var parseOptions = new CSharpParseOptions(LanguageVersion.Latest);
		var compilation = CSharpCompilation.Create(
			"GeneratorTestAssembly",
			sources.Select(s => CSharpSyntaxTree.ParseText(s, parseOptions)),
			References,
			new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

		GeneratorDriver driver = CSharpGeneratorDriver.Create(
			[new BonGenerator().AsSourceGenerator()],
			parseOptions: parseOptions);
		driver = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var diagnostics);

		var generated = driver.GetRunResult().Results
			.SelectMany(r => r.GeneratedSources)
			.Select(s => (s.HintName, s.SourceText.ToString()))
			.ToImmutableArray();

		return new GeneratorResult(diagnostics, output, generated);
	}
}
