namespace BunnyTail.CommonCode.Generator;

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using SourceGenerateHelper;

internal enum CloneCreation
{
    New,
    With,
    MemberwiseClone,
    Abstract
}

internal enum WriteAccess
{
    None,
    Assignment,
    Setter,
    Field,
    Unknown
}

internal sealed record CloneMember(ISymbol Symbol, ISymbol? Associated, IReadOnlyList<IPropertySymbol> ReturningProperties, bool IsNamed)
{
    public string Name => CloneMemberCollector.GetName(Symbol);

    public ITypeSymbol Type => CloneMemberCollector.GetMemberType(Symbol);

    public bool IsReadFromBase { get; init; }

    public bool IsWritable { get; init; }

    public bool IsPublic => Any(static x => x.DeclaredAccessibility == Accessibility.Public);

    public bool IsRequired => Symbol is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true };

    public bool Any(Func<ISymbol, bool> predicate) =>
        predicate(Symbol) || ((Associated is not null) && predicate(Associated)) || ReturningProperties.Any(predicate);

    public bool HasAttribute(Func<ISymbol, bool> predicate) =>
        predicate(Symbol) || ((Associated is not null) && predicate(Associated)) || ((ReturningProperties.Count > 0) && ReturningProperties.All(predicate));
}

internal static class CloneMemberCollector
{
    private const string CompilerGeneratedAttributeName = "System.Runtime.CompilerServices.CompilerGeneratedAttribute";
    private const string ReferenceAssemblyAttributeName = "System.Runtime.CompilerServices.ReferenceAssemblyAttribute";
    private const string RefSafetyRulesAttributeName = "System.Runtime.CompilerServices.RefSafetyRulesAttribute";

    public static List<CloneMember> GetMembers(INamedTypeSymbol symbol, CloneCreation creation, Compilation compilation)
    {
        var declaredMembers = MemberCollector.GetDeclaredMembers(symbol);
        var fields = new List<IFieldSymbol>();
        var events = new List<IEventSymbol>();
        for (var i = declaredMembers.Count - 1; i >= 0; i--)
        {
            AddFieldsAndEvents(declaredMembers[i], symbol, compilation, fields, events);
        }

        var backingFields = new Dictionary<ISymbol, int>(fields.Count, SymbolEqualityComparer.Default);
        for (var i = 0; i < fields.Count; i++)
        {
            if (GetBackedProperty(fields[i]) is { } property)
            {
                backingFields.Add(property, i);
            }
        }

        var members = new List<CloneMember>(fields.Count + events.Count);
        var stored = new bool[fields.Count];
        var returning = new List<IPropertySymbol>?[fields.Count];
        var visible = MemberCollector.GetInstanceMembers(declaredMembers);
        foreach (var member in visible)
        {
            if ((member is not IPropertySymbol property) || IsEqualityContract(property))
            {
                continue;
            }

            var index = GetStoredFieldIndex(property, fields, backingFields);
            var field = index < 0 ? null : fields[index];
            var canBeObsolete = MemberCollector.CanBeObsolete(property);
            var isReadable = MemberCollector.IsReadable(property, symbol, compilation, canBeObsolete);
            var isWritten = isReadable && IsWritten(property, field, creation, compilation);
            if ((field is null) && (GetWrittenProperty(property, isReadable, isWritten, compilation) is { } writtenProperty))
            {
                members.Add(new CloneMember(writtenProperty, null, [property], isReadable)
                {
                    IsReadFromBase = IsReadFromBase(property, symbol, canBeObsolete),
                    IsWritable = MemberCollector.IsWritable(writtenProperty, symbol, compilation, canBeObsolete)
                });
            }
            else if (isWritten)
            {
                members.Add(new CloneMember(property, field, [], true) { IsWritable = MemberCollector.IsWritable(property, symbol, compilation, canBeObsolete) });
                if (field is not null)
                {
                    stored[index] = true;
                }
            }
            else if (index >= 0)
            {
                (returning[index] ??= []).Add(property);
            }
        }

        var names = default(HashSet<ISymbol>);
        for (var i = 0; i < fields.Count; i++)
        {
            if (!stored[i])
            {
                names ??= new HashSet<ISymbol>(visible.OfType<IFieldSymbol>(), SymbolEqualityComparer.Default);
                members.Add(new CloneMember(fields[i], fields[i].AssociatedSymbol, GetReturningProperties(returning[i]), names.Contains(fields[i])));
            }
        }

        foreach (var e in events)
        {
            members.Add(new CloneMember(e, null, [], SymbolEqualityComparer.Default.Equals(e.ContainingType, symbol)));
        }

        return members;
    }

    private static void AddFieldsAndEvents(ImmutableArray<ISymbol> declaredMembers, INamedTypeSymbol symbol, Compilation compilation, List<IFieldSymbol> fields, List<IEventSymbol> events)
    {
        foreach (var member in declaredMembers)
        {
            if (member is IFieldSymbol { IsStatic: false } field)
            {
                if (IsSource(field.ContainingType, compilation) || compilation.IsSymbolAccessibleWithin(field, symbol, symbol))
                {
                    fields.Add(field);
                }
            }
            else if ((member is IEventSymbol { IsStatic: false, IsAbstract: false, AddMethod: { } add } e) &&
                     (add.IsImplicitlyDeclared || add.HasAttribute(CompilerGeneratedAttributeName)))
            {
                events.Add(e);
            }
        }
    }

    private static IPropertySymbol? GetBackedProperty(IFieldSymbol field) =>
        field.OriginalDefinition.AssociatedSymbol is IPropertySymbol property ? property.PartialDefinitionPart ?? property : null;

    private static bool IsEqualityContract(IPropertySymbol property) =>
        property.ContainingType.IsRecord && (property.Name == "EqualityContract");

    private static IPropertySymbol[] GetReturningProperties(List<IPropertySymbol>? properties)
    {
        if (properties is null)
        {
            return [];
        }

        return properties.Exists(static x => x.DeclaredAccessibility == Accessibility.Public)
            ? properties.Where(static x => x.DeclaredAccessibility == Accessibility.Public).ToArray()
            : properties.ToArray();
    }

    private static bool IsSource(INamedTypeSymbol type, Compilation compilation) =>
        SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.Assembly);

    private static bool IsReadFromBase(IPropertySymbol property, INamedTypeSymbol symbol, bool canBeObsolete) =>
        (property.SetMethod is null) &&
        SymbolEqualityComparer.Default.Equals(property.ContainingType, symbol) &&
        (property.OverriddenProperty is { } overridden) &&
        (overridden.GetOwnOrInheritedGetMethod() is { IsAbstract: false } getter) &&
        (!canBeObsolete || (!MemberCollector.IsObsoleteError(overridden, symbol) && !MemberCollector.IsObsoleteError(getter, symbol)));

    private static IPropertySymbol? GetWrittenProperty(IPropertySymbol property, bool isReadable, bool isWritten, Compilation compilation)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if (!current.IsAbstract &&
                (IsSource(current.ContainingType, compilation)
                    ? isWritten && (current.SetMethod is not null)
                    : CanBeCopied(current, isReadable)))
            {
                return current;
            }
        }

        return null;
    }

    private static bool CanBeCopied(IPropertySymbol property, bool isReadable)
    {
        var access = property.SetMethod is null ? GetWriteAccess(property, out _) : WriteAccess.Setter;
        return access == WriteAccess.Setter ? isReadable : access != WriteAccess.None;
    }

    public static WriteAccess GetWriteAccess(IPropertySymbol property, out string memberName)
    {
        var definition = property.OriginalDefinition;
        if (definition.ContainingModule.GetMetadata() is { } metadata)
        {
            var reader = metadata.GetMetadataReader();
            var setter = reader.GetPropertyDefinition((PropertyDefinitionHandle)MetadataTokens.EntityHandle(definition.MetadataToken)).GetAccessors().Setter;
            if (!setter.IsNil)
            {
                memberName = reader.GetString(reader.GetMethodDefinition(setter).Name);
                return WriteAccess.Setter;
            }
        }

        memberName = "<" + definition.MetadataName + ">k__BackingField";
        return GetFieldAccess(definition, memberName, definition.GetMethod!);
    }

    public static WriteAccess GetFieldAccess(ISymbol definition, string fieldName, IMethodSymbol accessor)
    {
        if (definition.ContainingModule.GetMetadata() is not { } metadata)
        {
            return definition.ContainingType.GetMembers(fieldName).IsEmpty ? WriteAccess.None : WriteAccess.Field;
        }

        var reader = metadata.GetMetadataReader();
        var fields = reader.GetTypeDefinition((TypeDefinitionHandle)MetadataTokens.EntityHandle(definition.ContainingType.MetadataToken)).GetFields();
        if (fields.Any(x => reader.StringComparer.Equals(reader.GetFieldDefinition(x).Name, fieldName)))
        {
            return WriteAccess.Field;
        }

        if (!accessor.HasAttribute(CompilerGeneratedAttributeName))
        {
            return WriteAccess.None;
        }

        return definition.ContainingAssembly.HasAttribute(ReferenceAssemblyAttributeName) && definition.ContainingModule.HasAttribute(RefSafetyRulesAttributeName)
            ? WriteAccess.Field
            : WriteAccess.Unknown;
    }

    private static bool IsWritten(IPropertySymbol property, IFieldSymbol? field, CloneCreation creation, Compilation compilation)
    {
        if (!IsSource(property.ContainingType, compilation) || (property.OriginalDefinition is { IsPartialDefinition: true, PartialImplementationPart: null }))
        {
            return true;
        }

        if (!property.ExplicitInterfaceImplementations.IsEmpty)
        {
            return false;
        }

        if (creation == CloneCreation.MemberwiseClone)
        {
            return (property.SetMethod is { } setter) && !HasBody(setter);
        }

        return ((field is not null) && SymbolEqualityComparer.Default.Equals(GetBackedProperty(field), property.OriginalDefinition)) ||
               ((property.DeclaredAccessibility == Accessibility.Public) &&
                ((property.GetMethod is null) || (property.SetMethod is null)
                    ? (field is null) && (creation != CloneCreation.With)
                    : property.SetMethod.IsInitOnly || (creation != CloneCreation.With) || (field is not { IsReadOnly: true })));
    }

    private static bool HasBody(IMethodSymbol method) =>
        (method.OriginalDefinition.PartialImplementationPart ?? method).DeclaringSyntaxReferences
            .Select(static x => x.GetSyntax())
            .Any(static x => x is AccessorDeclarationSyntax { Body: not null } or AccessorDeclarationSyntax { ExpressionBody: not null });

    private static int GetStoredFieldIndex(IPropertySymbol property, List<IFieldSymbol> fields, Dictionary<ISymbol, int> backingFields)
    {
        for (var current = property; current is not null; current = current.OverriddenProperty)
        {
            if (backingFields.TryGetValue(current.OriginalDefinition, out var index))
            {
                return index;
            }

            if (GetReturnedName(current) is { } name)
            {
                return FindFieldIndex(fields, name, current.ContainingType);
            }
        }

        return -1;
    }

    private static int FindFieldIndex(List<IFieldSymbol> fields, string name, INamedTypeSymbol type) =>
        fields.FindLastIndex(x => (x.AssociatedSymbol is null) &&
                                  String.Equals(GetName(x), name, StringComparison.Ordinal) &&
                                  IsSameOrBase(x.ContainingType, type));

    public static bool IsSameOrBase(INamedTypeSymbol type, INamedTypeSymbol derived)
    {
        for (var current = derived; current is not null; current = current.BaseType)
        {
            if (SymbolEqualityComparer.Default.Equals(current, type))
            {
                return true;
            }
        }

        return false;
    }

    private static string? GetReturnedName(IPropertySymbol property)
    {
        var syntax = (property.OriginalDefinition.PartialImplementationPart ?? property).DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as PropertyDeclarationSyntax;
        var getter = syntax?.AccessorList?.Accessors.FirstOrDefault(static x => x.IsKind(SyntaxKind.GetAccessorDeclaration));
        if ((syntax?.ExpressionBody ?? getter?.ExpressionBody) is { } body)
        {
            return GetIdentifier(body.Expression)?.Identifier.ValueText;
        }

        return getter?.Body is { } block ? GetReturnedName(block) : null;
    }

    private static string? GetReturnedName(BlockSyntax block)
    {
        var last = block.Statements.LastOrDefault() as ReturnStatementSyntax;
        var name = GetIdentifier(last?.Expression)?.Identifier.ValueText;
        if ((last is not null) && (name is null))
        {
            return null;
        }

        var isSimple = false;
        var nodes = new List<SyntaxNode>();
        foreach (var node in block.DescendantNodes(static x => x is not (SimpleNameSyntax or AnonymousFunctionExpressionSyntax or LocalFunctionStatementSyntax)))
        {
            if (node is ReturnStatementSyntax statement)
            {
                var identifier = GetIdentifier(statement.Expression);
                if ((identifier is null) || ((name is not null) && (identifier.Identifier.ValueText != name)))
                {
                    return null;
                }

                name = identifier.Identifier.ValueText;
                isSimple |= identifier.Parent is not MemberAccessExpressionSyntax;
            }
            else if (((GetLocalName(node) is { } local) && ((name is null) || (local == name))) ||
                     ((nodes.Count > 0) && (GetWrittenExpression(node) is not null)))
            {
                nodes.Add(node);
            }
        }

        return (name is null) || !isSimple || IsFieldValue(name, nodes) ? name : null;
    }

    private static IdentifierNameSyntax? GetIdentifier(ExpressionSyntax? expression) =>
        expression switch
        {
            IdentifierNameSyntax x => x,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax x } => x,
            ParenthesizedExpressionSyntax x => GetIdentifier(x.Expression),
            CastExpressionSyntax x => GetIdentifier(x.Expression),
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } x => GetIdentifier(x.Operand),
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } x => GetIdentifier(x.Left),
            AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceAssignmentExpression } x => GetIdentifier(x.Left),
            _ => null
        };

    private static string? GetLocalName(SyntaxNode node) =>
        node switch
        {
            VariableDeclaratorSyntax x => x.Identifier.ValueText,
            SingleVariableDesignationSyntax x => x.Identifier.ValueText,
            ForEachStatementSyntax x => x.Identifier.ValueText,
            _ => null
        };

    private static ExpressionSyntax? GetWrittenExpression(SyntaxNode node) =>
        node switch
        {
            AssignmentExpressionSyntax x => x.Left,
            ArgumentSyntax { RefKindKeyword.RawKind: (int)SyntaxKind.RefKeyword or (int)SyntaxKind.OutKeyword } x => x.Expression,
            PrefixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PreIncrementExpression or (int)SyntaxKind.PreDecrementExpression } x => x.Operand,
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.PostIncrementExpression or (int)SyntaxKind.PostDecrementExpression } x => x.Operand,
            _ => null
        };

    private static bool IsFieldValue(string name, List<SyntaxNode> nodes)
    {
        var isLocal = false;
        var isChanged = false;
        foreach (var node in nodes)
        {
            if (GetLocalName(node) == name)
            {
                isLocal = true;
                isChanged |= (node is not VariableDeclaratorSyntax { Initializer: null }) && (GetIdentifier(GetStoredValue(node))?.Identifier.ValueText != name);
            }
            else if (isLocal && (GetIdentifier(GetWrittenExpression(node)) is { } identifier) && (identifier.Identifier.ValueText == name))
            {
                if (identifier.Parent is MemberAccessExpressionSyntax)
                {
                    return true;
                }

                isChanged |= GetIdentifier(GetStoredValue(node))?.Identifier.ValueText != name;
            }
        }

        return !isChanged;
    }

    private static ExpressionSyntax? GetStoredValue(SyntaxNode node) =>
        node switch
        {
            VariableDeclaratorSyntax x => x.Initializer?.Value,
            SingleVariableDesignationSyntax x => x.FirstAncestorOrSelf<IsPatternExpressionSyntax>()?.Expression,
            AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression } x => x.Right,
            _ => null
        };

    public static string GetName(ISymbol symbol)
    {
        if (symbol is not IFieldSymbol { IsImplicitlyDeclared: true } field)
        {
            return symbol.Name;
        }

        var name = field.AssociatedSymbol?.Name ?? field.Name.Substring(1, field.Name.IndexOf('>') - 1);
        return name.Substring(name.LastIndexOf('.') + 1);
    }

    public static ITypeSymbol GetMemberType(ISymbol symbol) =>
        symbol switch
        {
            IFieldSymbol field => field.Type,
            IEventSymbol e => e.Type,
            _ => ((IPropertySymbol)symbol).Type
        };
}
