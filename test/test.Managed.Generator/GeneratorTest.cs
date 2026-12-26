namespace test.Managed.Generator;

public class GeneratorTest {

	[Fact]
	public void 対象属性のないクラスでは何も生成しない() {
		var result = GeneratorRunner.Run("""
			namespace Sample;

			public partial class Plain {
				public int A { get; set; }
			}
			""");

		Assert.Empty(result.GeneratorDiagnostics);
		Assert.Empty(result.GeneratedSources);
		Assert.Empty(result.CompilationErrors);
	}

	[Theory]
	[InlineData("[ToBon]", 1)]
	[InlineData("[ToBon(GenSerializeBon = false, GenToBon = true)]", 1)]
	[InlineData("[ToBon(GenSerializeBon = false, GenToBonString = true)]", 1)]
	[InlineData("[FromBon]", 1)]
	[InlineData("[ToBon(GenToBon = true, GenToBonString = true), FromBon]", 2)]
	public void 属性の組み合わせごとに生成コードをコンパイルできる(string attributes, int sourceCount) {
		var result = GeneratorRunner.Run($$"""
			using System;
			using System.Collections.Generic;
			using Bwerenzahca.Text.Bon;

			namespace Sample;

			public enum Kind { A, B }

			{{attributes}}
			public partial class Child {
				public int Id { get; set; }
			}

			{{attributes}}
			public partial class Parent {
				public bool Flag { get; set; }
				public byte Small { get; set; }
				public ulong? Large { get; set; }
				public float Single { get; set; }
				public decimal Money { get; set; }
				public string Text { get; set; } = "";
				public string? Optional { get; set; }
				public Kind Kind { get; set; }
				public DateOnly Date { get; set; }
				public TimeOnly Time { get; set; }
				public DateTime DateTime { get; set; }
				public DateTimeOffset Offset { get; set; }
				public Guid Guid { get; set; }
				public int[] Numbers { get; set; } = [];
				public IReadOnlyList<string?> Names { get; set; } = [];
				public Child? Child { get; set; }
				public List<Child> Children { get; set; } = [];
				public Dictionary<string, Child> Map { get; set; } = [];
			}
			""");

		Assert.Empty(result.GeneratorDiagnostics);
		Assert.Empty(result.CompilationErrors);
		Assert.Equal(sourceCount * 2, result.GeneratedSources.Length);  // Child と Parent
	}

	[Fact]
	public void 継承とinitとrequiredを使うクラスの生成コードをコンパイルできる() {
		var result = GeneratorRunner.Run("""
			using Bwerenzahca.Text.Bon;

			namespace Sample;

			[ToBon(GenToBon = true, GenToBonString = true), FromBon]
			public partial class Base {
				public required int Id { get; set; }
			}

			[ToBon(GenToBon = true, GenToBonString = true), FromBon]
			public partial class Derived : Base {
				public string Name { get; init; } = "";
			}
			""");

		Assert.Empty(result.GeneratorDiagnostics);
		Assert.Empty(result.CompilationErrors);
		Assert.Equal(4, result.GeneratedSources.Length);
	}

	[Theory]
	[InlineData("BONGEN001", "[ToBon] public class C { public int A { get; set; } }")]
	[InlineData("BONGEN002", "[ToBon] public partial class C { [DataMember, IgnoreDataMember] public int A { get; set; } }")]
	[InlineData("BONGEN003", "[ToBon] public partial class C { [DataMember(Name = \"a b\")] public int A { get; set; } }")]
	[InlineData("BONGEN004", "[ToBon] public partial class C { [DataMember(Name = \"B\")] public int A { get; set; } public int B { get; set; } }")]
	[InlineData("BONGEN005", "[ToBon] public partial class C { [DataMember(Order = 1)] public int A { get; set; } }")]
	[InlineData("BONGEN006", "[ToBon] public partial class C { public object A { get; set; } = new(); }")]
	[InlineData("BONGEN007", "public class D { public int X { get; set; } } [ToBon] public partial class C { public D? A { get; set; } }")]
	[InlineData("BONGEN008", "[ToBon] public partial class C { public C? A { get; set; } }")]
	[InlineData("BONGEN009", "[FromBon] public partial class C { public C(int a) { A = a; } public int A { get; set; } }")]
	[InlineData("BONGEN010", "[ToBon] public partial class C { }")]
	[InlineData("BONGEN011", "[ToBon] public static partial class C { }")]
	public void 生成できないクラスにはビルドエラーを報告する(string id, string declaration) {
		var result = GeneratorRunner.Run($$"""
			using System.Runtime.Serialization;
			using Bwerenzahca.Text.Bon;

			namespace Sample;

			{{declaration}}
			""");

		var diagnostic = Assert.Single(result.GeneratorDiagnostics);
		Assert.Equal(id, diagnostic.Id);
		Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, diagnostic.Severity);
		Assert.Empty(result.GeneratedSources);
	}
}
