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

    public bool HasAccessorLogic { get; init; }

    public bool IsFieldNamed { get; init; }

    public bool HasParameterAttribute { get; init; }

    public bool IsInitOnly => Symbol is IPropertySymbol { SetMethod.IsInitOnly: true };

    public bool IsPublic => Any(static x => x.DeclaredAccessibility == Accessibility.Public);

    public bool IsRequired => Symbol is IPropertySymbol { IsRequired: true } or IFieldSymbol { IsRequired: true };

    public CloneMember? GetStorage() =>
        (Associated is IFieldSymbol field) && (field.Type.IsValueType || SymbolEqualityComparer.Default.Equals(field.Type, Type))
            ? new CloneMember(field, field.AssociatedSymbol, [], IsFieldNamed)
            : null;

    public bool Any(Func<ISymbol, bool> predicate) =>
        predicate(Symbol) || ((Associated is not null) && predicate(Associated)) || ReturningProperties.Any(predicate);

    public bool HasAttribute(Func<ISymbol, bool> predicate) =>
        predicate(Symbol) || ((Associated is not null) && predicate(Associated)) || ((ReturningProperties.Count > 0) && ReturningProperties.All(predicate)) ||
        (HasParameterAttribute && (CloneMemberCollector.GetAttributedParameter(Symbol) is { } parameter) && predicate(parameter));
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
            var declaration = MemberCollector.GetCompleteDeclaration(property);
            var canBeObsolete = MemberCollector.CanBeObsolete(property, declaration);
            var isReadable = MemberCollector.IsReadable(property, symbol, compilation, canBeObsolete);
            var isWritten = isReadable && IsWritten(property, field, creation, compilation);
            if ((field is null) && (GetWrittenProperty(property, isReadable, isWritten, compilation) is { } writtenProperty))
            {
                var writtenDeclaration = ReferenceEquals(writtenProperty, property) ? declaration : MemberCollector.GetCompleteDeclaration(writtenProperty);
                members.Add(new CloneMember(writtenProperty, null, [property], isReadable)
                {
                    IsReadFromBase = IsReadFromBase(property, symbol, canBeObsolete),
                    IsWritable = MemberCollector.IsWritable(writtenProperty, symbol, compilation, canBeObsolete),
                    HasAccessorLogic = HasAccessorLogic(writtenProperty, writtenDeclaration),
                    HasParameterAttribute = HasParameterAttribute(writtenProperty, writtenDeclaration)
                });
            }
            else if (isWritten)
            {
                var hasAccessorLogic = (creation is CloneCreation.New or CloneCreation.With) && HasAccessorLogic(property, declaration);
                members.Add(new CloneMember(property, field, [], true)
                {
                    IsWritable = MemberCollector.IsWritable(property, symbol, compilation, canBeObsolete),
                    HasAccessorLogic = hasAccessorLogic,
                    IsFieldNamed = (field is not null) && (hasAccessorLogic || (property.SetMethod is { IsInitOnly: true })) && Contains(visible, field),
                    HasParameterAttribute = HasParameterAttribute(property, declaration)
                });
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
                members.Add(new CloneMember(fields[i], fields[i].AssociatedSymbol, GetReturningProperties(returning[i]), names.Contains(fields[i]))
                {
                    HasParameterAttribute = (fields[i] is { IsImplicitlyDeclared: true, AssociatedSymbol: null }) && (GetAttributedParameter(fields[i]) is not null)
                });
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

    public static bool IsInitializedWithStatic(ISymbol symbol)
    {
        var name = GetName(symbol);
        var type = symbol.ContainingType.OriginalDefinition;
        foreach (var reference in symbol.OriginalDefinition.DeclaringSyntaxReferences)
        {
            if (IsStatic(GetInitializer(reference.GetSyntax()), type, null))
            {
                return true;
            }
        }

        var isChained = false;
        foreach (var constructor in type.InstanceConstructors)
        {
            if (CanBeCalledWithoutArguments(constructor) && (GetConstructorSyntax(constructor) is { } syntax))
            {
                if (IsInitializedWithStatic(syntax, name, type))
                {
                    return true;
                }

                isChained = isChained || syntax.Initializer.IsKind(SyntaxKind.ThisConstructorInitializer);
            }
        }

        if (isChained)
        {
            foreach (var constructor in type.InstanceConstructors)
            {
                if (!CanBeCalledWithoutArguments(constructor) && (GetConstructorSyntax(constructor) is { } syntax) && IsInitializedWithStatic(syntax, name, type))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool CanBeCalledWithoutArguments(IMethodSymbol constructor)
    {
        foreach (var parameter in constructor.Parameters)
        {
            if (!parameter.IsOptional && !parameter.IsParams)
            {
                return false;
            }
        }

        return true;
    }

    private static ConstructorDeclarationSyntax? GetConstructorSyntax(IMethodSymbol constructor) =>
        constructor.DeclaringSyntaxReferences.IsEmpty ? null : constructor.DeclaringSyntaxReferences[0].GetSyntax() as ConstructorDeclarationSyntax;

    private static bool IsInitializedWithStatic(ConstructorDeclarationSyntax constructor, string name, INamedTypeSymbol type)
    {
        if (constructor.Initializer is { RawKind: (int)SyntaxKind.ThisConstructorInitializer } initializer)
        {
            foreach (var argument in initializer.ArgumentList.Arguments)
            {
                if (IsStatic(argument.Expression, type, constructor))
                {
                    return true;
                }
            }
        }

        foreach (var node in constructor.DescendantNodes())
        {
            if ((node is AssignmentExpressionSyntax assignment) && (GetIdentifier(assignment.Left)?.Identifier.ValueText == name) && IsStatic(assignment.Right, type, constructor))
            {
                return true;
            }
        }

        return false;
    }

    private static ExpressionSyntax? GetInitializer(SyntaxNode node) =>
        node switch
        {
            VariableDeclaratorSyntax x => x.Initializer?.Value,
            PropertyDeclarationSyntax x => x.Initializer?.Value,
            _ => null
        };

    private static bool IsStatic(ExpressionSyntax? expression, INamedTypeSymbol type, ConstructorDeclarationSyntax? constructor) =>
        expression switch
        {
            IdentifierNameSyntax x => !IsParameter(x, constructor) && (FindMember(type, x.Identifier.ValueText) is { IsStatic: true }),
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or BaseExpressionSyntax } => false,
            MemberAccessExpressionSyntax { Expression: IdentifierNameSyntax x } => !IsParameter(x, constructor) && (FindMember(type, x.Identifier.ValueText) is null or { IsStatic: true }),
            MemberAccessExpressionSyntax x => (x.Expression is GenericNameSyntax or AliasQualifiedNameSyntax or PredefinedTypeSyntax) || IsStatic(x.Expression, type, constructor),
            ParenthesizedExpressionSyntax x => IsStatic(x.Expression, type, constructor),
            CastExpressionSyntax x => IsStatic(x.Expression, type, constructor),
            PostfixUnaryExpressionSyntax x => IsStatic(x.Operand, type, constructor),
            AssignmentExpressionSyntax x => IsStatic(x.Right, type, constructor),
            BinaryExpressionSyntax { RawKind: (int)SyntaxKind.CoalesceExpression } x => IsStatic(x.Left, type, constructor) || IsStatic(x.Right, type, constructor),
            ConditionalExpressionSyntax x => IsStatic(x.WhenTrue, type, constructor) || IsStatic(x.WhenFalse, type, constructor),
            _ => false
        };

    private static bool IsParameter(IdentifierNameSyntax identifier, ConstructorDeclarationSyntax? constructor) =>
        constructor?.ParameterList.Parameters.Any(x => x.Identifier.ValueText == identifier.Identifier.ValueText) == true;

    private static ISymbol? FindMember(INamedTypeSymbol? type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers(name))
            {
                if (member is IFieldSymbol or IPropertySymbol)
                {
                    return member;
                }
            }
        }

        return type is null ? null : FindMember(type.ContainingType, name);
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

    private static bool HasParameterAttribute(IPropertySymbol property, SyntaxNode? declaration) =>
        property.ContainingType.IsRecord &&
        (declaration is null or ParameterSyntax { AttributeLists.Count: > 0 }) &&
        (GetAttributedParameter(property) is not null);

    public static IParameterSymbol? GetAttributedParameter(ISymbol symbol)
    {
        var name = GetName(symbol);
        return symbol.ContainingType.InstanceConstructors
            .SelectMany(static x => x.Parameters)
            .FirstOrDefault(x => (x.Name == name) && !x.GetAttributes().IsEmpty);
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

    private static bool Contains(List<ISymbol> members, ISymbol symbol)
    {
        foreach (var member in members)
        {
            if (SymbolEqualityComparer.Default.Equals(member, symbol))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasAccessorLogic(IPropertySymbol property, SyntaxNode? declaration)
    {
        var syntax = (declaration is null) || (property.OriginalDefinition.PartialImplementationPart is not null) ? GetSyntax(property) : declaration as PropertyDeclarationSyntax;
        if (syntax is null)
        {
            return false;
        }

        var getter = default(string);
        var setter = default(string);
        var hasSetter = false;
        foreach (var accessor in syntax.AccessorList?.Accessors ?? [])
        {
            if (accessor.IsKind(SyntaxKind.GetAccessorDeclaration))
            {
                getter = GetPassedName(accessor, static x => x);
            }
            else
            {
                hasSetter = true;
                setter = GetPassedName(accessor, static x => x is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.SimpleAssignmentExpression, Right: IdentifierNameSyntax { Identifier.ValueText: "value" } } assignment ? assignment.Left : null);
            }
        }

        return (getter is null) || ((getter != setter) && (hasSetter || (getter.Length > 0))) || (property.OriginalDefinition is { IsPartialDefinition: true, PartialImplementationPart: null });
    }

    private static PropertyDeclarationSyntax? GetSyntax(IPropertySymbol property) =>
        (property.OriginalDefinition.PartialImplementationPart ?? property).DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as PropertyDeclarationSyntax;

    private static string? GetPassedName(AccessorDeclarationSyntax accessor, Func<ExpressionSyntax?, ExpressionSyntax?> selector)
    {
        if ((accessor.Body is null) && (accessor.ExpressionBody is null))
        {
            return string.Empty;
        }

        var expression = accessor.ExpressionBody?.Expression ?? (accessor.Body!.Statements.Count == 1 ? accessor.Body.Statements[0] : null) switch
        {
            ReturnStatementSyntax x => x.Expression,
            ExpressionStatementSyntax x => x.Expression,
            _ => null
        };
        return selector(expression) switch
        {
            FieldExpressionSyntax => string.Empty,
            IdentifierNameSyntax x => x.Identifier.ValueText,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax, Name: IdentifierNameSyntax x } => x.Identifier.ValueText,
            _ => null
        };
    }

    public static List<(string Name, bool IsReplaced)> GetWrittenNames(IPropertySymbol property)
    {
        var names = new List<(string Name, bool IsReplaced)>();
        foreach (var accessor in GetSyntax(property)?.AccessorList?.Accessors ?? [])
        {
            if (accessor.IsKind(SyntaxKind.GetAccessorDeclaration))
            {
                continue;
            }

            foreach (var node in accessor.DescendantNodes())
            {
                var written = (node is InvocationExpressionSyntax invocation) && invocation.ArgumentList.DescendantNodes().Any(static x => x is IdentifierNameSyntax { Identifier.ValueText: "value" })
                    ? invocation.Expression
                    : GetWrittenExpression(node);
                if ((written is not null) && (GetRootName(written) is { } name))
                {
                    names.Add((name, written is IdentifierNameSyntax or MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or BaseExpressionSyntax }));
                }
            }
        }

        return names;
    }

    public static bool OnlyCallsMethods(IPropertySymbol property)
    {
        var isCalled = false;
        foreach (var accessor in GetSyntax(property)?.AccessorList?.Accessors ?? [])
        {
            if (accessor.IsKind(SyntaxKind.GetAccessorDeclaration))
            {
                continue;
            }

            foreach (var node in accessor.DescendantNodes())
            {
                if ((node is ThisExpressionSyntax and not { Parent: MemberAccessExpressionSyntax }) ||
                    (node is AssignmentExpressionSyntax { RawKind: (int)SyntaxKind.AddAssignmentExpression }))
                {
                    return false;
                }

                isCalled = isCalled || ((node is InvocationExpressionSyntax) && IsDiscarded(node));
            }
        }

        return isCalled;
    }

    private static bool IsDiscarded(SyntaxNode node) =>
        node.Parent switch
        {
            ExpressionStatementSyntax or ArrowExpressionClauseSyntax => true,
            ConditionalAccessExpressionSyntax parent => IsDiscarded(parent),
            _ => false
        };

    private static string? GetRootName(ExpressionSyntax expression) =>
        expression switch
        {
            IdentifierNameSyntax x => x.Identifier.ValueText,
            MemberAccessExpressionSyntax { Expression: ThisExpressionSyntax or BaseExpressionSyntax } x => x.Name.Identifier.ValueText,
            MemberAccessExpressionSyntax x => GetRootName(x.Expression),
            ElementAccessExpressionSyntax x => GetRootName(x.Expression),
            ParenthesizedExpressionSyntax x => GetRootName(x.Expression),
            PostfixUnaryExpressionSyntax { RawKind: (int)SyntaxKind.SuppressNullableWarningExpression } x => GetRootName(x.Operand),
            _ => null
        };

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
        var syntax = GetSyntax(property);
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
