namespace BunnyTail.CommonCode.Generator;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

using SourceGenerateHelper;

internal static class PointerTypes
{
    public static bool IsPointer(ITypeSymbol type) =>
        type.TypeKind is TypeKind.Pointer or TypeKind.FunctionPointer;

    public static bool ContainsPointer(ITypeSymbol type) =>
        type.ContainsType(IsPointer);

    public static bool AllowsUnsafe(Compilation compilation) =>
        compilation.Options is CSharpCompilationOptions { AllowUnsafe: true };

    public static bool NeedsUnsafe(ITypeSymbol type, Compilation compilation) =>
        AllowsUnsafe(compilation) && ContainsPointer(type);

    public static void BeginBody(SourceBuilder builder, bool isUnsafe)
    {
        builder.BeginScope();
        if (isUnsafe)
        {
            builder.Indent().Append("unsafe").NewLine();
            builder.BeginScope();
        }
    }

    public static void EndBody(SourceBuilder builder, bool isUnsafe)
    {
        if (isUnsafe)
        {
            builder.EndScope();
        }

        builder.EndScope();
    }
}
