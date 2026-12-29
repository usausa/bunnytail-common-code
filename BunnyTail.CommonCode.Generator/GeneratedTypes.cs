namespace BunnyTail.CommonCode.Generator;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

using Microsoft.CodeAnalysis;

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

    public static void AddUsings(ref List<UsingInfo>? usings, Compilation compilation, INamedTypeSymbol symbol, ISymbol member, ITypeSymbol memberType)
    {
        if (!IsUndefined(memberType))
        {
            return;
        }

        AddUsings(ref usings, compilation, member);
        for (var type = symbol; (type is not null) && !SymbolEqualityComparer.Default.Equals(type, member.ContainingType); type = type.BaseType)
        {
            AddUsings(ref usings, compilation, type);
        }
    }

    public static bool IsUndefined(ITypeSymbol type) =>
        type.ContainsType(static x => x.TypeKind == TypeKind.Error);

    public static void AddUsings(ref List<UsingInfo>? usings, Compilation compilation, ISymbol symbol)
    {
        foreach (var reference in symbol.DeclaringSyntaxReferences)
        {
            if (!compilation.ContainsSyntaxTree(reference.SyntaxTree))
            {
                continue;
            }

            var list = usings ??= [];
            list.AddRange(compilation.GetSemanticModel(reference.SyntaxTree).GetUsings(reference.GetSyntax()).Where(x => !list.Contains(x)));
        }
    }
}
