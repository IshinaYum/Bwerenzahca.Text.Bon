using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace System.Runtime.CompilerServices {
	// netstandard2.0 で record / init を使うために必要
	internal static class IsExternalInit { }
}

namespace Bwerenzahca.Text.Bon.Generator {

	/// <summary>要素の等値で比較する配列。パイプラインのキャッシュを効かせるために使う。</summary>
	internal readonly struct EquatableArray<T>(T[] items): IEquatable<EquatableArray<T>>, IEnumerable<T> where T: IEquatable<T> {
		private readonly T[]? items = items;

		private T[] Items => items ?? [];

		public bool Equals(EquatableArray<T> other) => Items.SequenceEqual(other.Items);
		public override bool Equals(object? obj) => obj is EquatableArray<T> other && Equals(other);
		public override int GetHashCode() => Items.Aggregate(17, (hash, item) => unchecked(hash * 31 + item.GetHashCode()));
		public IEnumerator<T> GetEnumerator() => Items.AsEnumerable().GetEnumerator();
		IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
	}

	/// <summary>構文木を保持しない、等値比較できる診断。</summary>
	internal sealed record DiagnosticInfo(
		DiagnosticDescriptor Descriptor, string FilePath, TextSpan Span, LinePositionSpan LineSpan, EquatableArray<string> Arguments) {

		public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, Location location, params string[] arguments) {
			var lineSpan = location.GetLineSpan();
			return new(descriptor, lineSpan.Path ?? "", location.SourceSpan, lineSpan.Span, new(arguments));
		}

		public Diagnostic ToDiagnostic()
			=> Diagnostic.Create(Descriptor, Location.Create(FilePath, Span, LineSpan), Arguments.ToArray<object>());
	}

	/// <summary>1クラス分の生成結果。エラーがあれば <see cref="Source"/> は null。</summary>
	internal sealed record GenerationResult(string HintName, string? Source, EquatableArray<DiagnosticInfo> Diagnostics);
}
