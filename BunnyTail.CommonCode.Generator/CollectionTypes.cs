namespace BunnyTail.CommonCode.Generator;

using System.Collections.Immutable;
using System.Linq;

using Microsoft.CodeAnalysis;

using SourceGenerateHelper;

internal static class CollectionTypes
{
    public static bool IsImmutableArray(ITypeSymbol type) =>
        type.HasFullyQualifiedMetadataName("System.Collections.Immutable.ImmutableArray`1");

    public static bool IsArraySegment(ITypeSymbol type) =>
        type.HasFullyQualifiedMetadataName("System.ArraySegment`1");

    public static bool IsHashSet(ITypeSymbol type) =>
        type.HasFullyQualifiedMetadataName("System.Collections.Generic.HashSet`1");

    public static bool IsDictionary(ITypeSymbol type) =>
        type.HasFullyQualifiedMetadataName("System.Collections.Generic.Dictionary`2");

    public static bool IsReadOnlyCollection(ITypeSymbol type) =>
        type.HasFullyQualifiedMetadataName("System.Collections.ObjectModel.ReadOnlyCollection`1") ||
        type.HasFullyQualifiedMetadataName("System.Collections.ObjectModel.ReadOnlyDictionary`2") ||
        type.HasFullyQualifiedMetadataName("System.Collections.ObjectModel.ReadOnlySet`1");

    public static INamedTypeSymbol? FindEnumerable(ITypeSymbol type, ImmutableArray<INamedTypeSymbol> interfaces, out bool isAmbiguous)
    {
        isAmbiguous = false;
        if (IsEnumerable(type))
        {
            return (INamedTypeSymbol)type;
        }

        var enumerable = default(INamedTypeSymbol?);
        foreach (var x in interfaces)
        {
            if (!IsEnumerable(x))
            {
                continue;
            }

            enumerable ??= x;
            isAmbiguous = isAmbiguous || !SymbolEqualityComparer.Default.Equals(enumerable, x);
        }

        return enumerable;
    }

    private static bool IsEnumerable(ITypeSymbol type) =>
        type.HasFullyQualifiedMetadataName("System.Collections.Generic.IEnumerable`1");

    public static ImmutableArray<INamedTypeSymbol> GetInterfaces(ITypeSymbol type) =>
        type is ITypeParameterSymbol typeParameter
            ? [.. typeParameter.ConstraintTypes.SelectMany(static x => x is INamedTypeSymbol { TypeKind: TypeKind.Interface } named ? named.AllInterfaces.Insert(0, named) : GetInterfaces(x))]
            : type.AllInterfaces;

    public static string? GetAssignedCondition(ITypeSymbol type)
    {
        if (type.CanBeNull())
        {
            return " is not null";
        }

        if (IsImmutableArray(type))
        {
            return " is { IsDefault: false }";
        }

        return IsArraySegment(type) ? ".Array is not null" : null;
    }
}
