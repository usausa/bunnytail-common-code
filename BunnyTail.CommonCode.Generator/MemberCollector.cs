namespace BunnyTail.CommonCode.Generator;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using SourceGenerateHelper;

internal static class MemberCollector
{
    private const string ObsoleteAttributeName = "System.ObsoleteAttribute";

    public static List<ISymbol> GetInstanceMembers(INamedTypeSymbol type) =>
        GetInstanceMembers(GetDeclaredMembers(type));

    public static List<ImmutableArray<ISymbol>> GetDeclaredMembers(INamedTypeSymbol type)
    {
        var declaredMembers = new List<ImmutableArray<ISymbol>>();
        for (var current = type; current is not null; current = GetBaseType(current))
        {
            declaredMembers.Add(current.GetMembers());
        }

        return declaredMembers;
    }

    private static INamedTypeSymbol? GetBaseType(INamedTypeSymbol type) =>
        type.BaseType is { SpecialType: not (SpecialType.System_Object or SpecialType.System_ValueType) } baseType ? baseType : null;

    public static List<ISymbol> GetInstanceMembers(List<ImmutableArray<ISymbol>> declaredMembers)
    {
        var members = new List<ISymbol>();
        var hidden = new HashSet<string>(StringComparer.Ordinal);
        var declared = declaredMembers[0];
        for (var i = 1; i < declaredMembers.Count; i++)
        {
            AddInstanceMembers(declared, hidden, members);
            hidden.UnionWith(declared.Select(static x => x.Name));
            declared = declaredMembers[i].RemoveAll(static x => x.DeclaredAccessibility == Accessibility.Private);
        }

        AddInstanceMembers(declared, hidden, members);
        members.Reverse();
        return members;
    }

    private static void AddInstanceMembers(ImmutableArray<ISymbol> declared, HashSet<string> hidden, List<ISymbol> members)
    {
        for (var i = declared.Length - 1; i >= 0; i--)
        {
            var member = declared[i];
            if (!member.IsStatic &&
                (member is IPropertySymbol { IsIndexer: false } or IFieldSymbol { AssociatedSymbol: null, IsImplicitlyDeclared: false }) &&
                !hidden.Contains(member.Name) &&
                !IsRemoved(member))
            {
                members.Add(member);
            }
        }
    }

    private static bool IsRemoved(ISymbol member) =>
        (member.FindAttribute(ObsoleteAttributeName) is { } attribute) &&
        attribute.TryGetConstructorArgument<bool>(1, out var isError) &&
        isError;

    public static bool HasEffectiveAttribute(ISymbol member, string attributeName) =>
        FindEffectiveAttribute(member, attributeName) is not null;

    public static AttributeData? FindEffectiveAttribute(ISymbol member, string attributeName) =>
        member.FindAttribute(attributeName, CanInheritAttribute(member, attributeName));

    private static bool CanInheritAttribute(ISymbol member, string attributeName)
    {
        for (var current = (member as IPropertySymbol)?.OverriddenProperty; current is not null; current = current.OverriddenProperty)
        {
            if (CanHaveAttribute(current, attributeName) ||
                ((current.OriginalDefinition.PartialImplementationPart is { } implementation) && CanHaveAttribute(implementation, attributeName)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool CanHaveAttribute(IPropertySymbol property, string attributeName)
    {
        if (GetCompleteDeclaration(property) is not PropertyDeclarationSyntax declaration)
        {
            return true;
        }

        foreach (var list in declaration.AttributeLists)
        {
            foreach (var attribute in list.Attributes)
            {
                if (IsNameOf(attribute.Name, attributeName))
                {
                    return true;
                }
            }
        }

        return false;
    }

    public static SyntaxNode? GetCompleteDeclaration(IPropertySymbol property)
    {
        var syntax = property.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax();
        if ((syntax is PropertyDeclarationSyntax declaration) &&
            declaration.Modifiers.Any(SyntaxKind.PartialKeyword) &&
            (property.OriginalDefinition is { IsPartialDefinition: false, PartialDefinitionPart: null }))
        {
            return null;
        }

        return syntax;
    }

    private static bool IsNameOf(NameSyntax name, string attributeName) =>
        name switch
        {
            QualifiedNameSyntax x => IsNameOf(x.Right, attributeName),
            AliasQualifiedNameSyntax x => IsNameOf(x.Name, attributeName),
            SimpleNameSyntax x => IsNameOf(x.Identifier.ValueText.AsSpan(), attributeName.AsSpan(attributeName.LastIndexOf('.') + 1)),
            _ => false
        };

    private static bool IsNameOf(ReadOnlySpan<char> name, ReadOnlySpan<char> attributeName) =>
        attributeName.StartsWith(name, StringComparison.Ordinal) && (attributeName.Slice(name.Length) is "" or "Attribute");

    public static bool IsReadable(IPropertySymbol property, INamedTypeSymbol symbol, Compilation compilation) =>
        IsReadable(property, symbol, compilation, CanBeObsolete(property));

    public static bool IsReadable(IPropertySymbol property, INamedTypeSymbol symbol, Compilation compilation, bool canBeObsolete) =>
        (property.GetOwnOrInheritedGetMethod() is { } getter) && IsUsable(getter, symbol, compilation, canBeObsolete);

    public static bool IsWritable(IPropertySymbol property, INamedTypeSymbol symbol, Compilation compilation, bool canBeObsolete) =>
        (property.SetMethod is { } setter) && IsUsable(setter, symbol, compilation, canBeObsolete);

    private static bool IsUsable(IMethodSymbol accessor, INamedTypeSymbol symbol, Compilation compilation, bool canBeObsolete) =>
        (SymbolEqualityComparer.Default.Equals(accessor.ContainingType, symbol) || compilation.IsSymbolAccessibleWithin(accessor, symbol)) &&
        (!canBeObsolete || !IsObsoleteError(GetFirstDeclaration(accessor), symbol));

    private static IMethodSymbol GetFirstDeclaration(IMethodSymbol accessor)
    {
        while (accessor.OverriddenMethod is { } overridden)
        {
            accessor = overridden;
        }

        return accessor;
    }

    public static bool IsObsoleteError(ISymbol symbol, ISymbol within) =>
        symbol.IsObsolete(out var isError) && isError && !within.IsObsolete();

    public static bool CanBeObsolete(ISymbol symbol) =>
        symbol.DeclaringSyntaxReferences.IsEmpty ||
        symbol.DeclaringSyntaxReferences.Any(static x => (x.GetSyntax() is MemberDeclarationSyntax declaration) && HasObsoleteAttribute(declaration.AttributeLists)) ||
        ((symbol is IMethodSymbol { PartialImplementationPart: { } implementation }) && CanBeObsolete(implementation));

    public static bool CanBeObsolete(IPropertySymbol property) =>
        CanBeObsolete(property, GetCompleteDeclaration(property));

    public static bool CanBeObsolete(IPropertySymbol property, SyntaxNode? declaration)
    {
        var isOverridden = false;
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if (CanBeObsolete(isOverridden ? GetCompleteDeclaration(current) : declaration, isOverridden) ||
                ((current.OriginalDefinition.PartialImplementationPart is { } implementation) && CanBeObsolete(GetCompleteDeclaration(implementation), isOverridden)))
            {
                return true;
            }

            isOverridden = true;
        }

        return false;
    }

    private static bool CanBeObsolete(SyntaxNode? syntax, bool includesProperty)
    {
        if (syntax is null)
        {
            return true;
        }

        return (syntax is PropertyDeclarationSyntax declaration) &&
               ((includesProperty && HasObsoleteAttribute(declaration.AttributeLists)) ||
                (declaration.AccessorList?.Accessors.IndexOf(static x => HasObsoleteAttribute(x.AttributeLists)) >= 0));
    }

    private static bool HasObsoleteAttribute(SyntaxList<AttributeListSyntax> lists) =>
        lists.IndexOf(static x => x.Attributes.IndexOf(static y => IsNameOf(y.Name, ObsoleteAttributeName) && CanBeError(y)) >= 0) >= 0;

    private static bool CanBeError(AttributeSyntax attribute) =>
        (attribute.ArgumentList?.Arguments is { Count: > 1 } arguments) &&
        (arguments[1].NameEquals is null) &&
        !arguments[0].Expression.IsKind(SyntaxKind.FalseLiteralExpression) &&
        !arguments[1].Expression.IsKind(SyntaxKind.FalseLiteralExpression);
}
