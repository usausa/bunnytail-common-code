namespace BunnyTail.CommonCode.Generator;

using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using SourceGenerateHelper;

[Generator]
public sealed class EqualityGenerator : IIncrementalGenerator
{
    private const string GenerateAttributeName = "BunnyTail.CommonCode.GenerateEqualityAttribute";
    private const string IgnoreAttributeName = "BunnyTail.CommonCode.IgnoreEqualityAttribute";

    private const string EqualityHelperName = "global::BunnyTail.CommonCode.EqualityHelper.";

    // ------------------------------------------------------------
    // Initialize
    // ------------------------------------------------------------

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var targetProvider = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                GenerateAttributeName,
                static (node, _) => IsTypeSyntax(node),
                static (ctx, _) => GetTypeModel(ctx))
            .Collect();

        context.ReportDiagnostics(targetProvider
            .SelectMany(static (x, _) => GeneratedTypes.SelectDiagnostics(x, "GenerateEquality").Distinct()));

        var models = targetProvider
            .SelectMany(static (x, _) => GeneratedTypes.SelectTypes(x))
            .WithTrackingName("Models");
        context.RegisterSourceOutput(
            models,
            static (spc, type) => Execute(spc, type));
    }

    private static bool IsTypeSyntax(SyntaxNode node) =>
        node is TypeDeclarationSyntax and not InterfaceDeclarationSyntax;

    private static Result<TypeModel> GetTypeModel(GeneratorAttributeSyntaxContext context)
    {
        var syntax = (TypeDeclarationSyntax)context.TargetNode;
        var symbol = (INamedTypeSymbol)context.TargetSymbol;

        if (!context.CanAddPartialDeclaration())
        {
            return Results.Error<TypeModel>(new DiagnosticInfo(Diagnostics.EqualityInvalidTypeDefinition, syntax.Identifier.GetLocation(), symbol.Name));
        }

        var ns = String.IsNullOrEmpty(symbol.ContainingNamespace.Name) ? string.Empty : symbol.ContainingNamespace.ToDisplayString();

        var containingTypes = symbol.GetContainingTypes()
            .Select(static x => new ContainingTypeModel(x.GetDeclarationName(), x.GetDeclarationKeyword()))
            .ToArray();

        var attr = context.Attributes[0];

        var generateOperators = !attr.TryGetNamedArgument<bool>(nameof(TypeModel.GenerateOperators), out var generates) || generates;
        var deepCollectionEquality = attr.TryGetNamedArgument<bool>("DeepCollectionEquality", out var comparesElements) && comparesElements;

        var compilation = context.SemanticModel.Compilation;
        var properties = new List<PropertyModel>();
        var diagnostics = new List<DiagnosticInfo>();
        var usings = default(List<UsingInfo>?);
        var isUnsafe = false;
        foreach (var member in MemberCollector.GetInstanceMembers(symbol))
        {
            if ((member is not IPropertySymbol property) || (property.DeclaredAccessibility != Accessibility.Public))
            {
                continue;
            }

            if ((syntax is UnionDeclarationSyntax) && !property.IsImplicitlyDeclared)
            {
                continue;
            }

            if (!MemberCollector.IsReadable(property, symbol, compilation))
            {
                continue;
            }

            if (MemberCollector.HasEffectiveAttribute(property, IgnoreAttributeName))
            {
                continue;
            }

            var typeArguments = default(string?);
            var collection = deepCollectionEquality ? ClassifyCollection(property.Type, out typeArguments) : CollectionKind.None;
            if (!IsComparable(property.Type) || ((collection != CollectionKind.None) && !HasComparableElements(property.Type)))
            {
                diagnostics.Add(new DiagnosticInfo(
                    Diagnostics.EqualityPropertyNotComparable,
                    property.Locations.FirstOrDefault(static x => x.IsInSource) ?? syntax.Identifier.GetLocation(),
                    property.Name,
                    property.Type.ToDisplayString()));
                continue;
            }

            properties.Add(new PropertyModel(
                property.Name,
                collection,
                collection is CollectionKind.None or CollectionKind.ArraySegment ? null : CollectionTypes.GetAssignedCondition(property.Type),
                property.Type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable),
                typeArguments));
            isUnsafe = isUnsafe || PointerTypes.NeedsUnsafe(property.Type, compilation);
            GeneratedTypes.AddUsings(ref usings, compilation, symbol, property, property.Type);
        }

        if (properties.Count == 0)
        {
            return diagnostics.Count > 0
                ? Results.Errors<TypeModel>(diagnostics)
                : Results.Error<TypeModel>(new DiagnosticInfo(Diagnostics.EqualityNoProperties, syntax.Identifier.GetLocation(), symbol.Name));
        }

        var overridableBaseTypes = GetOverridableBaseTypes(symbol, compilation, ref usings, out var notOverridableBaseType);
        var inheritedEquals = FindInheritedEquals(symbol);
        var overridesEquals = (inheritedEquals is not null) && IsOverridable(inheritedEquals);
        if ((inheritedEquals is not null) && !overridesEquals)
        {
            notOverridableBaseType ??= inheritedEquals.ContainingType;
        }

        if (notOverridableBaseType is not null)
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.EqualityBaseNotOverridable, syntax.Identifier.GetLocation(), symbol.Name, notOverridableBaseType.Name));
        }

        var className = symbol.GetDeclarationName();
        return new Result<TypeModel>(
            new TypeModel(
                ns,
                new EquatableArray<ContainingTypeModel>(containingTypes),
                className,
                symbol.GetDeclarationKeyword(),
                symbol.IsValueType,
                symbol.IsRefLikeType,
                symbol.IsRecord,
                symbol.IsSealed,
                overridesEquals,
                (inheritedEquals is not null) && !overridesEquals,
                new EquatableArray<BaseTypeModel>(overridableBaseTypes),
                generateOperators,
                new EquatableArray<PropertyModel>(properties),
                isUnsafe,
                HintNameBuilder.BuildFromType(symbol, "Equality"),
                symbol.ToDisplayString(),
                usings is null ? default : new EquatableArray<UsingInfo>(usings)),
            new EquatableArray<DiagnosticInfo>(diagnostics));
    }

    private static bool IsComparable(ITypeSymbol type) =>
        !type.CanBeRefStruct() && !PointerTypes.IsPointer(type);

    private static bool HasComparableElements(ITypeSymbol type) =>
        type switch
        {
            IArrayTypeSymbol array => !PointerTypes.IsPointer(array.ElementType),
            INamedTypeSymbol named => !named.TypeArguments.Any(static x => x.CanBeRefStruct()),
            _ => true
        };

    private static List<BaseTypeModel> GetOverridableBaseTypes(INamedTypeSymbol symbol, Compilation compilation, ref List<UsingInfo>? usings, out INamedTypeSymbol? notOverridableBaseType)
    {
        var types = new List<BaseTypeModel>();
        notOverridableBaseType = null;
        for (var type = symbol.BaseType; (type is not null) && (type.SpecialType != SpecialType.System_Object); type = type.BaseType)
        {
            var method = FindEquals(type, type);
            var isGenerated = (method is null) && type.HasAttribute(GenerateAttributeName);
            if (isGenerated || ((method is not null) && IsOverridable(method)))
            {
                if (!IsEqualsClosed(symbol, type))
                {
                    types.Add(new BaseTypeModel(type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable), PointerTypes.NeedsUnsafe(type, compilation)));
                    GeneratedTypes.AddUsings(ref usings, compilation, symbol, type, type);
                }
            }
            else if (method is not null)
            {
                notOverridableBaseType ??= type;
            }

            if (isGenerated)
            {
                break;
            }
        }

        return types;
    }

    private static bool IsOverridable(IMethodSymbol method) =>
        (method.IsVirtual || method.IsOverride || method.IsAbstract) && !method.IsSealed;

    private static bool IsEqualsClosed(INamedTypeSymbol symbol, INamedTypeSymbol parameterType)
    {
        if (FindEquals(symbol, parameterType) is not null)
        {
            return true;
        }

        for (var type = symbol.BaseType; type is not null; type = type.BaseType)
        {
            if (FindEquals(type, parameterType) is { IsSealed: true })
            {
                return true;
            }
        }

        return false;
    }

    private static IMethodSymbol? FindEquals(INamedTypeSymbol type, INamedTypeSymbol parameterType)
    {
        foreach (var member in type.GetMembers("Equals"))
        {
            if ((member is IMethodSymbol { IsStatic: false, Arity: 0, DeclaredAccessibility: Accessibility.Public, Parameters: { Length: 1 } parameters } method) &&
                (parameters[0].RefKind == RefKind.None) &&
                SymbolEqualityComparer.Default.Equals(parameters[0].Type, parameterType))
            {
                return method;
            }
        }

        return null;
    }

    private static IMethodSymbol? FindInheritedEquals(INamedTypeSymbol symbol)
    {
        for (var type = symbol.BaseType; (type is not null) && (type.SpecialType != SpecialType.System_Object); type = type.BaseType)
        {
            if (FindEquals(type, symbol) is { } method)
            {
                return method;
            }
        }

        return null;
    }

    private static CollectionKind ClassifyCollection(ITypeSymbol typeSymbol, out string? typeArguments)
    {
        typeArguments = null;
        if (typeSymbol.SpecialType == SpecialType.System_String)
        {
            return CollectionKind.None;
        }

        if (typeSymbol is IArrayTypeSymbol array)
        {
            if (array.IsSZArray)
            {
                return CollectionKind.Sequence;
            }

            typeArguments = array.ElementType.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable);
            return CollectionKind.MultiDimensionalArray;
        }

        if (CollectionTypes.IsImmutableArray(typeSymbol))
        {
            return CollectionKind.ImmutableArray;
        }

        if (CollectionTypes.IsArraySegment(typeSymbol))
        {
            typeArguments = GetTypeArguments((INamedTypeSymbol)typeSymbol);
            return CollectionKind.ArraySegment;
        }

        if (CollectionTypes.IsHashSet(typeSymbol))
        {
            return CollectionKind.HashSet;
        }

        var interfaces = CollectionTypes.GetInterfaces(typeSymbol);
        var enumerable = CollectionTypes.FindEnumerable(typeSymbol, interfaces, out var isAmbiguous);
        if (enumerable is null)
        {
            return CollectionKind.None;
        }

        var kind = CollectionKind.Sequence;
        for (var i = -1; i < interfaces.Length; i++)
        {
            if ((i < 0 ? typeSymbol : interfaces[i]) is not INamedTypeSymbol { IsGenericType: true } named)
            {
                continue;
            }

            if (named.HasFullyQualifiedMetadataName("System.Collections.Generic.IDictionary`2") ||
                named.HasFullyQualifiedMetadataName("System.Collections.Generic.IReadOnlyDictionary`2"))
            {
                if (!IsNotNull(named.TypeArguments[0]))
                {
                    typeArguments = isAmbiguous ? "global::System.Collections.Generic.KeyValuePair<" + GetTypeArguments(named) + ">" : null;
                    return CollectionKind.Unordered;
                }

                typeArguments = isAmbiguous ? GetTypeArguments(named) : null;
                return CollectionTypes.IsDictionary(typeSymbol) ? CollectionKind.Dictionary : CollectionKind.UnorderedPairs;
            }

            if ((kind == CollectionKind.Sequence) &&
                (named.HasFullyQualifiedMetadataName("System.Collections.Generic.ISet`1") ||
                 named.HasFullyQualifiedMetadataName("System.Collections.Generic.IReadOnlySet`1")))
            {
                kind = CollectionKind.Unordered;
                enumerable = named;
            }
        }

        typeArguments = isAmbiguous ? GetTypeArguments(enumerable) : null;
        return kind;
    }

    private static string GetTypeArguments(INamedTypeSymbol type) =>
        String.Join(", ", type.TypeArguments.Select(static x => x.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable)));

    private static bool IsNotNull(ITypeSymbol type)
    {
        if (type.IsNullableType())
        {
            return false;
        }

        return (type is not ITypeParameterSymbol parameter) ||
               parameter.IsValueType ||
               parameter.HasNotNullConstraint ||
               (parameter.HasReferenceTypeConstraint && (parameter.ReferenceTypeConstraintNullableAnnotation != NullableAnnotation.Annotated)) ||
               parameter.ConstraintTypes.Any(IsNotNull);
    }

    // ------------------------------------------------------------
    // Generator
    // ------------------------------------------------------------

    private static void Execute(SourceProductionContext context, TypeModel type)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        using var builder = new SourceBuilder();
        BuildSource(builder, type);

        context.AddSource(type.HintName, builder);
    }

    private static void BuildSource(SourceBuilder builder, TypeModel type)
    {
        var containingTypes = type.ContainingTypes;
        var properties = type.Properties;

        builder.AutoGenerated();
        builder.EnableNullable();
        builder.Disable("CS0612, CS0618");
        builder.NewLine();
        builder.Usings(type.Usings, false);

        if (!String.IsNullOrEmpty(type.Namespace))
        {
            builder.Namespace(type.Namespace);
            builder.NewLine();
            builder.Usings(type.Usings, true);
        }

        foreach (var ct in containingTypes)
        {
            builder.Indent()
                .Append("partial ")
                .Append(ct.Keyword)
                .Append(" ")
                .Append(ct.ClassName)
                .NewLine();
            builder.BeginScope();
        }

        builder.Indent()
            .Append("partial ")
            .Append(type.Keyword)
            .Append(" ")
            .Append(type.ClassName);
        if (!type.IsRecord && !type.IsRefLike)
        {
            builder
                .Append(" : global::System.IEquatable<")
                .Append(type.ClassName)
                .Append(">");
        }

        builder.NewLine();
        builder.BeginScope();

        // Equals(object?)
        if (type.IsRefLike)
        {
            builder.Indent().Append("public override bool Equals(object? obj) => false;").NewLine();
            builder.NewLine();
        }
        else if (!type.IsRecord)
        {
            builder.Indent()
                .Append("public override bool Equals(object? obj) => obj is ")
                .Append(type.ClassName)
                .Append(" other && Equals(other);")
                .NewLine();
            builder.NewLine();
        }

        foreach (var baseType in type.OverridableBaseTypes)
        {
            builder.Indent()
                .Append(baseType.IsUnsafe ? "public sealed override unsafe bool Equals(" : "public sealed override bool Equals(")
                .Append(baseType.TypeName)
                .Append("? other) => Equals((object?)other);")
                .NewLine();
            builder.NewLine();
        }

        // Equals(T) for value types, Equals(T?) for reference types
        builder.Indent()
            .Append("public ")
            .AppendIf(type.HidesEquals, "new ")
            .Append(type.OverridesEquals ? "override " : type.IsSealed ? string.Empty : "virtual ")
            .Append("bool Equals(")
            .Append(type.ClassName)
            .Append(type.IsValueType ? " other)" : "? other)")
            .NewLine();
        PointerTypes.BeginBody(builder, type.IsUnsafe);

        if (!type.IsValueType)
        {
            builder.Indent().Append("if (other is null)").NewLine();
            builder.BeginScope();
            builder.Indent().Append("return false;").NewLine();
            builder.EndScope();

            builder.Indent().Append("if (global::System.Object.ReferenceEquals(this, other))").NewLine();
            builder.BeginScope();
            builder.Indent().Append("return true;").NewLine();
            builder.EndScope();

            if (!type.IsSealed)
            {
                builder.Indent().Append(type.IsRecord ? "if (this.EqualityContract != other.EqualityContract)" : "if (this.GetType() != other.GetType())").NewLine();
                builder.BeginScope();
                builder.Indent().Append("return false;").NewLine();
                builder.EndScope();
            }
        }

        builder.Indent().Append("return ");

        for (var i = 0; i < properties.Count; i++)
        {
            var prop = properties[i];
            if (i > 0)
            {
                builder.Indent().Append("    ");
            }

            var name = CSharpIdentifier.Escape(prop.Name);
            if (prop.Collection != CollectionKind.None)
            {
                builder
                    .Append(EqualityHelperName)
                    .Append(prop.Collection switch
                    {
                        CollectionKind.Unordered or CollectionKind.HashSet => "UnorderedEqual",
                        CollectionKind.UnorderedPairs or CollectionKind.Dictionary => "DictionaryEqual",
                        CollectionKind.MultiDimensionalArray => "ArrayEqual",
                        _ => "SequenceEqual"
                    })
                    .Append(GetTypeArgumentList(prop))
                    .Append("(this.")
                    .Append(name)
                    .Append(", other.")
                    .Append(name)
                    .Append(")");
            }
            else
            {
                builder
                    .Append("global::System.Collections.Generic.EqualityComparer<")
                    .Append(prop.TypeName)
                    .Append(">.Default.Equals(this.")
                    .Append(name)
                    .Append(", other.")
                    .Append(name)
                    .Append(")");
            }

            if (i < (properties.Count - 1))
            {
                builder.Append(" &&").NewLine();
            }
        }

        builder.Append(";").NewLine();
        PointerTypes.EndBody(builder, type.IsUnsafe);
        builder.NewLine();

        // GetHashCode
        builder.Indent().Append("public override int GetHashCode()").NewLine();
        PointerTypes.BeginBody(builder, type.IsUnsafe);
        builder.Indent().Append("var hash = new global::System.HashCode();").NewLine();
        foreach (var prop in properties)
        {
            var name = CSharpIdentifier.Escape(prop.Name);
            if (prop.Collection == CollectionKind.None)
            {
                builder.Indent().Append("hash.Add(this.").Append(name).Append(");").NewLine();
                continue;
            }

            if (prop.AssignedCondition is not null)
            {
                builder.Indent().Append("if (this.").Append(name).Append(prop.AssignedCondition).Append(")").NewLine();
                builder.BeginScope();
            }

            if (prop.Collection is CollectionKind.Unordered or CollectionKind.HashSet)
            {
                builder.Indent().Append("hash.Add(").Append(EqualityHelperName).Append("GetUnorderedHashCode").Append(GetTypeArgumentList(prop)).Append("(this.").Append(name).Append("));").NewLine();
            }
            else if (prop.Collection is CollectionKind.UnorderedPairs or CollectionKind.Dictionary)
            {
                builder.Indent().Append("hash.Add(").Append(EqualityHelperName).Append("GetDictionaryHashCode").Append(GetTypeArgumentList(prop)).Append("(this.").Append(name).Append("));").NewLine();
            }
            else
            {
                builder.Indent().Append("foreach (var item in ");
                if (prop.Collection == CollectionKind.ArraySegment)
                {
                    builder.Append("(global::System.ReadOnlySpan").Append(GetTypeArgumentList(prop)).Append(")");
                }
                else if (prop is { Collection: CollectionKind.Sequence, TypeArguments: not null })
                {
                    builder.Append("(global::System.Collections.Generic.IEnumerable").Append(GetTypeArgumentList(prop)).Append(")");
                }
                builder.Append("this.").Append(name).Append(")").NewLine();
                builder.BeginScope();
                builder.Indent().Append("hash.Add(item);").NewLine();
                builder.EndScope();
            }

            if (prop.AssignedCondition is not null)
            {
                builder.EndScope();
            }
        }
        builder.Indent().Append("return hash.ToHashCode();").NewLine();
        PointerTypes.EndBody(builder, type.IsUnsafe);

        // Operators
        if (type.GenerateOperators && !type.IsRecord)
        {
            builder.NewLine();
            if (type.IsValueType)
            {
                builder.Indent()
                    .Append("public static bool operator ==(")
                    .Append(type.ClassName)
                    .Append(" left, ")
                    .Append(type.ClassName)
                    .Append(" right) => left.Equals(right);")
                    .NewLine();
                builder.NewLine();
                builder.Indent()
                    .Append("public static bool operator !=(")
                    .Append(type.ClassName)
                    .Append(" left, ")
                    .Append(type.ClassName)
                    .Append(" right) => !left.Equals(right);")
                    .NewLine();
            }
            else
            {
                builder.Indent()
                    .Append("public static bool operator ==(")
                    .Append(type.ClassName)
                    .Append("? left, ")
                    .Append(type.ClassName)
                    .Append("? right) =>")
                    .NewLine();
                builder.Indent()
                    .Append("    global::System.Object.ReferenceEquals(left, right) || (left is not null && left.Equals(right));")
                    .NewLine();
                builder.NewLine();
                builder.Indent()
                    .Append("public static bool operator !=(")
                    .Append(type.ClassName)
                    .Append("? left, ")
                    .Append(type.ClassName)
                    .Append("? right) => !(left == right);")
                    .NewLine();
            }
        }

        builder.EndScope();

        for (var i = 0; i < containingTypes.Count; i++)
        {
            builder.EndScope();
        }
    }

    private static string GetTypeArgumentList(PropertyModel property) =>
        property.TypeArguments is null ? string.Empty : "<" + property.TypeArguments + ">";

    // ------------------------------------------------------------
    // Model
    // ------------------------------------------------------------

    private sealed record ContainingTypeModel(
        string ClassName,
        string Keyword);

    private sealed record BaseTypeModel(
        string TypeName,
        bool IsUnsafe);

    private enum CollectionKind
    {
        None,
        Sequence,
        ImmutableArray,
        ArraySegment,
        MultiDimensionalArray,
        Unordered,
        HashSet,
        UnorderedPairs,
        Dictionary
    }

    private sealed record PropertyModel(
        string Name,
        CollectionKind Collection,
        string? AssignedCondition,
        string TypeName,
        string? TypeArguments);

    private sealed record TypeModel(
        string Namespace,
        EquatableArray<ContainingTypeModel> ContainingTypes,
        string ClassName,
        string Keyword,
        bool IsValueType,
        bool IsRefLike,
        bool IsRecord,
        bool IsSealed,
        bool OverridesEquals,
        bool HidesEquals,
        EquatableArray<BaseTypeModel> OverridableBaseTypes,
        bool GenerateOperators,
        EquatableArray<PropertyModel> Properties,
        bool IsUnsafe,
        string HintName,
        string DisplayName,
        EquatableArray<UsingInfo> Usings) : IGeneratedType;
}
