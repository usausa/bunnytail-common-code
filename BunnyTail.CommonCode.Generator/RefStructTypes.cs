namespace BunnyTail.CommonCode.Generator;

using Microsoft.CodeAnalysis;

internal static class RefStructTypes
{
    public static bool CanBeRefStruct(this ITypeSymbol type) =>
        type.IsRefLikeType || (type is ITypeParameterSymbol { AllowsRefLikeType: true });
}
