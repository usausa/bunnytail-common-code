namespace BunnyTail.CommonCode.Generator;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

using SourceGenerateHelper;

internal interface IGeneratedType
{
    string HintName { get; }

    string DisplayName { get; }
}

internal static class GeneratedTypes
{
    public static IEnumerable<DiagnosticInfo> SelectDiagnostics<T>(ImmutableArray<Result<T>> results, string attributeName)
        where T : IEquatable<T>, IGeneratedType =>
        results.SelectDiagnostics()
            .Concat(FindHintNameCollisions(results).Values.Select(x => new DiagnosticInfo(Diagnostics.HintNameCollision, null, attributeName, x.Item.DisplayName, x.Other.DisplayName)));

    public static ImmutableArray<T> SelectTypes<T>(ImmutableArray<Result<T>> results)
        where T : IEquatable<T>, IGeneratedType
    {
        var collisions = FindHintNameCollisions(results);
        var generated = new HashSet<string>(StringComparer.Ordinal);
        return results.SelectValue()
            .Where(x => !collisions.ContainsKey(x.HintName) && generated.Add(x.HintName))
            .ToImmutableArray();
    }

    private static IReadOnlyDictionary<string, (T Item, T Other)> FindHintNameCollisions<T>(ImmutableArray<Result<T>> results)
        where T : IEquatable<T>, IGeneratedType =>
        HintNameBuilder.FindCollisions(results.SelectValue(), static x => x.HintName);
}
