namespace BunnyTail.CommonCode.Generator;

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
