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

        var generateOperators = GetBoolArg(attr, nameof(TypeModel.GenerateOperators)) ?? true;
        var deepCollectionEquality = GetBoolArg(attr, "DeepCollectionEquality") ?? false;

        var compilation = context.SemanticModel.Compilation;
        var properties = new List<PropertyModel>();
        var diagnostics = new List<DiagnosticInfo>();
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

            if (!IsComparable(property.Type, deepCollectionEquality))
            {
                diagnostics.Add(new DiagnosticInfo(
                    Diagnostics.EqualityPropertyNotComparable,
                    property.Locations.FirstOrDefault(static x => x.IsInSource) ?? syntax.Identifier.GetLocation(),
                    property.Name,
                    property.Type.ToDisplayString()));
                continue;
            }

            var collection = deepCollectionEquality ? ClassifyCollection(property.Type) : CollectionKind.None;
            var segmentElementType = collection == CollectionKind.ArraySegment ? ((INamedTypeSymbol)property.Type).TypeArguments[0] : null;
            properties.Add(new PropertyModel(
                property.Name,
                collection,
                collection is CollectionKind.None or CollectionKind.ArraySegment ? null : CollectionTypes.GetAssignedCondition(property.Type),
                property.Type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable),
                segmentElementType?.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable)));
            isUnsafe = isUnsafe || PointerTypes.NeedsUnsafe(property.Type, compilation);
        }

        if (properties.Count == 0)
        {
            return diagnostics.Count > 0
                ? Results.Errors<TypeModel>(diagnostics)
                : Results.Error<TypeModel>(new DiagnosticInfo(Diagnostics.EqualityNoProperties, syntax.Identifier.GetLocation(), symbol.Name));
        }

        var overridableBaseTypes = GetOverridableBaseTypes(symbol, compilation, out var notOverridableBaseType);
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
                new EquatableArray<BaseTypeModel>(overridableBaseTypes),
                generateOperators,
                new EquatableArray<PropertyModel>(properties),
                isUnsafe,
                HintNameBuilder.BuildFromType(symbol, "Equality"),
                symbol.ToDisplayString()),
            new EquatableArray<DiagnosticInfo>(diagnostics));
    }

    private static bool IsComparable(ITypeSymbol type, bool deepCollectionEquality) =>
        !type.IsRefLikeType &&
        !PointerTypes.IsPointer(deepCollectionEquality && (type is IArrayTypeSymbol array) ? array.ElementType : type);

    private static List<BaseTypeModel> GetOverridableBaseTypes(INamedTypeSymbol symbol, Compilation compilation, out INamedTypeSymbol? notOverridableBaseType)
    {
        var types = new List<BaseTypeModel>();
        notOverridableBaseType = null;
        for (var type = symbol.BaseType; (type is not null) && (type.SpecialType != SpecialType.System_Object); type = type.BaseType)
        {
            var method = FindEquals(type, type);
            var isGenerated = (method is null) && type.HasAttribute(GenerateAttributeName);
            if (isGenerated || ((method is not null) && (method.IsVirtual || method.IsOverride || method.IsAbstract) && !method.IsSealed))
            {
                if (!IsEqualsClosed(symbol, type))
                {
                    types.Add(new BaseTypeModel(type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable), PointerTypes.NeedsUnsafe(type, compilation)));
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

    private static IMethodSymbol? FindEquals(INamedTypeSymbol type, INamedTypeSymbol parameterType) =>
        type.GetMembers("Equals")
            .OfType<IMethodSymbol>()
            .FirstOrDefault(x => !x.IsStatic &&
                                 (x.Arity == 0) &&
                                 (x.DeclaredAccessibility == Accessibility.Public) &&
                                 (x.Parameters.Length == 1) &&
                                 (x.Parameters[0].RefKind == RefKind.None) &&
                                 SymbolEqualityComparer.Default.Equals(x.Parameters[0].Type, parameterType));

    private static bool? GetBoolArg(AttributeData attr, string name)
    {
        var arg = attr.NamedArguments.FirstOrDefault(x => x.Key == name);
        if (arg.Value.IsNull)
        {
            return null;
        }

        if (arg.Value.Value is bool b)
        {
            return b;
        }

        return null;
    }

    private static CollectionKind ClassifyCollection(ITypeSymbol typeSymbol)
    {
        if (typeSymbol.SpecialType == SpecialType.System_String)
        {
            return CollectionKind.None;
        }

        if (typeSymbol is IArrayTypeSymbol)
        {
            return CollectionKind.Sequence;
        }

        if (CollectionTypes.IsImmutableArray(typeSymbol))
        {
            return CollectionKind.ImmutableArray;
        }

        if (CollectionTypes.IsArraySegment(typeSymbol))
        {
            return CollectionKind.ArraySegment;
        }

        if (CollectionTypes.IsHashSet(typeSymbol))
        {
            return CollectionKind.HashSet;
        }

        var kind = CollectionKind.None;
        foreach (var type in Self(typeSymbol).Concat(typeSymbol.AllInterfaces))
        {
            if (type is not INamedTypeSymbol { IsGenericType: true } named)
            {
                continue;
            }

            if (named.HasFullyQualifiedMetadataName("System.Collections.Generic.IDictionary`2") ||
                named.HasFullyQualifiedMetadataName("System.Collections.Generic.IReadOnlyDictionary`2"))
            {
                if (!IsNotNull(named.TypeArguments[0]))
                {
                    return CollectionKind.Unordered;
                }

                return CollectionTypes.IsDictionary(typeSymbol) ? CollectionKind.Dictionary : CollectionKind.UnorderedPairs;
            }

            if (named.HasFullyQualifiedMetadataName("System.Collections.Generic.ISet`1") ||
                named.HasFullyQualifiedMetadataName("System.Collections.Generic.IReadOnlySet`1"))
            {
                kind = CollectionKind.Unordered;
            }
            else if ((kind == CollectionKind.None) && named.HasFullyQualifiedMetadataName("System.Collections.Generic.IEnumerable`1"))
            {
                kind = CollectionKind.Sequence;
            }
        }

        return kind;

        static IEnumerable<ITypeSymbol> Self(ITypeSymbol symbol)
        {
            yield return symbol;
        }
    }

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

        if (!String.IsNullOrEmpty(type.Namespace))
        {
            builder.Namespace(type.Namespace);
            builder.NewLine();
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
            .Append(type.IsSealed ? "public bool Equals(" : "public virtual bool Equals(")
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
                    .Append(prop.Collection switch
                    {
                        CollectionKind.Unordered or CollectionKind.HashSet => "__UnorderedEqualOrBothNull(this.",
                        CollectionKind.UnorderedPairs or CollectionKind.Dictionary => "__DictionaryEqualOrBothNull(this.",
                        _ => "__SequenceEqualOrBothNull(this."
                    })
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
                builder.Indent().Append("hash.Add(__UnorderedHash(this.").Append(name).Append("));").NewLine();
            }
            else if (prop.Collection is CollectionKind.UnorderedPairs or CollectionKind.Dictionary)
            {
                builder.Indent().Append("hash.Add(__DictionaryHash(this.").Append(name).Append("));").NewLine();
            }
            else
            {
                builder.Indent().Append("foreach (var item in ");
                if (prop.SegmentElementTypeName is not null)
                {
                    builder.Append("(global::System.ReadOnlySpan<").Append(prop.SegmentElementTypeName).Append(">)");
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

        // Comparison helpers
        if (properties.Any(static x => x.Collection == CollectionKind.Sequence))
        {
            BuildSequenceEqual(builder);
        }

        if (properties.Any(static x => x.Collection == CollectionKind.ImmutableArray))
        {
            BuildSpanEqual(builder, "global::System.Collections.Immutable.ImmutableArray<__T>", ".IsDefault", "a.AsSpan(), b.AsSpan()");
        }

        if (properties.Any(static x => x.Collection == CollectionKind.ArraySegment))
        {
            BuildSpanEqual(builder, "global::System.ArraySegment<__T>", ".Array is null", "(global::System.ReadOnlySpan<__T>)a, (global::System.ReadOnlySpan<__T>)b");
        }

        var hasUnorderedPairs = properties.Any(static x => x.Collection is CollectionKind.UnorderedPairs or CollectionKind.Dictionary);
        if (hasUnorderedPairs)
        {
            BuildDictionaryEqual(builder);
            BuildUnorderedPairsHash(builder);
        }

        if (properties.Any(static x => x.Collection == CollectionKind.Dictionary))
        {
            BuildDictionaryHash(builder);
        }

        var hasUnordered = properties.Any(static x => x.Collection is CollectionKind.Unordered or CollectionKind.HashSet);
        if (hasUnordered)
        {
            BuildUnorderedEqual(builder);
            BuildUnorderedHash(builder);
        }

        if (properties.Any(static x => x.Collection == CollectionKind.HashSet))
        {
            BuildHashSetHash(builder);
        }

        if (hasUnorderedPairs || hasUnordered)
        {
            BuildUnorderedRestEqual(builder);
            BuildCanLookUp(builder);
        }

        builder.EndScope();

        for (var i = 0; i < containingTypes.Count; i++)
        {
            builder.EndScope();
        }
    }

    private static void BuildSequenceEqual(SourceBuilder builder)
    {
        builder.NewLine();
        BuildEqualSignature(builder, "__SequenceEqualOrBothNull<__T>", "global::System.Collections.Generic.IEnumerable<__T>?");
        builder.BeginScope();
        builder.Indent().Append("if (a is null)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return b is null;").NewLine();
        builder.EndScope();
        builder.Indent().Append("if (b is null)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("return global::System.Linq.Enumerable.SequenceEqual(a, b);").NewLine();
        builder.EndScope();
    }

    private static void BuildSpanEqual(SourceBuilder builder, string type, string unassigned, string spans)
    {
        builder.NewLine();
        BuildEqualSignature(builder, "__SequenceEqualOrBothNull<__T>", type);
        builder.BeginScope();
        builder.Indent().Append("if (a").Append(unassigned).Append(")").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return b").Append(unassigned).Append(";").NewLine();
        builder.EndScope();
        builder.Indent().Append("if (b").Append(unassigned).Append(")").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("return global::System.MemoryExtensions.SequenceEqual(").Append(spans).Append(", null);").NewLine();
        builder.EndScope();
    }

    private static void BuildEqualSignature(SourceBuilder builder, string name, string type)
    {
        builder.Indent().Append("private static bool ").Append(name).Append("(").NewLine();
        builder.Indent().Append("    ").Append(type).Append(" a,").NewLine();
        builder.Indent().Append("    ").Append(type).Append(" b)").NewLine();
    }

    private static void BuildDictionaryEqual(SourceBuilder builder)
    {
        builder.NewLine();
        builder.Indent().Append("private static bool __DictionaryEqualOrBothNull<__TKey, __TValue>(").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerable<global::System.Collections.Generic.KeyValuePair<__TKey, __TValue>>? a,").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerable<global::System.Collections.Generic.KeyValuePair<__TKey, __TValue>>? b)").NewLine();
        builder.Indent().Append("    where __TKey : notnull").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (global::System.Object.ReferenceEquals(a, b))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return true;").NewLine();
        builder.EndScope();
        builder.Indent().Append("if ((a is null) || (b is null))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("if ((a.GetType() == typeof(global::System.Collections.Generic.Dictionary<__TKey, __TValue>)) && (b.GetType() == typeof(global::System.Collections.Generic.Dictionary<__TKey, __TValue>)))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return __DictionaryEqual((global::System.Collections.Generic.Dictionary<__TKey, __TValue>)a, (global::System.Collections.Generic.Dictionary<__TKey, __TValue>)b);").NewLine();
        builder.EndScope();
        builder.Indent().Append("using var left = a.GetEnumerator();").NewLine();
        builder.Indent().Append("using var right = b.GetEnumerator();").NewLine();
        builder.Indent().Append("while (left.MoveNext())").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (!right.MoveNext())").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("var x = left.Current;").NewLine();
        builder.Indent().Append("var y = right.Current;").NewLine();
        builder.Indent().Append("var isSameKey = global::System.Collections.Generic.EqualityComparer<__TKey>.Default.Equals(x.Key, y.Key);").NewLine();
        builder.Indent().Append("if (!isSameKey || !global::System.Collections.Generic.EqualityComparer<__TValue>.Default.Equals(x.Value, y.Value))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return __DictionaryRestEqual(a, b, left, right, isSameKey, 0);").NewLine();
        builder.EndScope();
        builder.EndScope();
        builder.Indent().Append("return !right.MoveNext();").NewLine();
        builder.EndScope();
        builder.NewLine();
        builder.Indent().Append("private static bool __DictionaryEqual<__TKey, __TValue>(").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.Dictionary<__TKey, __TValue> a,").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.Dictionary<__TKey, __TValue> b)").NewLine();
        builder.Indent().Append("    where __TKey : notnull").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (a.Count != b.Count)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("if (a.Count == 0)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return true;").NewLine();
        builder.EndScope();
        builder.Indent().Append("var left = a.GetEnumerator();").NewLine();
        builder.Indent().Append("var right = b.GetEnumerator();").NewLine();
        builder.Indent().Append("for (var rest = a.Count; left.MoveNext() && right.MoveNext(); rest--)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var x = left.Current;").NewLine();
        builder.Indent().Append("var y = right.Current;").NewLine();
        builder.Indent().Append("var isSameKey = global::System.Collections.Generic.EqualityComparer<__TKey>.Default.Equals(x.Key, y.Key);").NewLine();
        builder.Indent().Append("if (!isSameKey || !global::System.Collections.Generic.EqualityComparer<__TValue>.Default.Equals(x.Value, y.Value))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (!__CanLookUp(a.Comparer) || !__CanLookUp(b.Comparer))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return __DictionaryRestEqual(a, b, left, right, isSameKey, rest);").NewLine();
        builder.EndScope();
        builder.Indent().Append("if (isSameKey)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("do").NewLine();
        builder.BeginScope();
        builder.Indent().Append("y = right.Current;").NewLine();
        builder.Indent().Append("if (!a.TryGetValue(y.Key, out var value) || !global::System.Collections.Generic.EqualityComparer<__TValue>.Default.Equals(value, y.Value))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.EndScope();
        builder.Indent().Append("while (right.MoveNext());").NewLine();
        builder.Indent().Append("return true;").NewLine();
        builder.EndScope();
        builder.EndScope();
        builder.Indent().Append("return true;").NewLine();
        builder.EndScope();
        builder.NewLine();
        builder.Indent().Append("private static bool __DictionaryRestEqual<__TKey, __TValue>(").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerable<global::System.Collections.Generic.KeyValuePair<__TKey, __TValue>> a,").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerable<global::System.Collections.Generic.KeyValuePair<__TKey, __TValue>> b,").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerator<global::System.Collections.Generic.KeyValuePair<__TKey, __TValue>> left,").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerator<global::System.Collections.Generic.KeyValuePair<__TKey, __TValue>> right,").NewLine();
        builder.Indent().Append("    bool isSameKey,").NewLine();
        builder.Indent().Append("    int capacity)").NewLine();
        builder.Indent().Append("    where __TKey : notnull").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var values = new global::System.Collections.Generic.Dictionary<global::System.ValueTuple<__TKey>, __TValue>(capacity);").NewLine();
        builder.Indent().Append("do").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var x = left.Current;").NewLine();
        builder.Indent().Append("if (!values.TryAdd(new(x.Key), x.Value))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("using var first = a.GetEnumerator();").NewLine();
        builder.Indent().Append("using var second = b.GetEnumerator();").NewLine();
        builder.Indent().Append("return first.MoveNext() && second.MoveNext() && __UnorderedRestEqual(first, second, 0);").NewLine();
        builder.EndScope();
        builder.EndScope();
        builder.Indent().Append("while (left.MoveNext());").NewLine();
        builder.Indent().Append("if (isSameKey)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("do").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var y = right.Current;").NewLine();
        builder.Indent().Append("if (!values.Remove(new(y.Key), out var value) || !global::System.Collections.Generic.EqualityComparer<__TValue>.Default.Equals(value, y.Value))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.EndScope();
        builder.Indent().Append("while (right.MoveNext());").NewLine();
        builder.Indent().Append("return values.Count == 0;").NewLine();
        builder.EndScope();
    }

    private static void BuildUnorderedPairsHash(SourceBuilder builder)
    {
        builder.NewLine();
        builder.Indent().Append("private static int __DictionaryHash<__TKey, __TValue>(global::System.Collections.Generic.IEnumerable<global::System.Collections.Generic.KeyValuePair<__TKey, __TValue>> source)").NewLine();
        builder.Indent().Append("    where __TKey : notnull").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var hash = 0;").NewLine();
        builder.Indent().Append("foreach (var item in source)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("hash = unchecked(hash + __DictionaryItemHash(item));").NewLine();
        builder.EndScope();
        builder.Indent().Append("return hash;").NewLine();
        builder.EndScope();
        builder.NewLine();
        builder.Indent().Append("[global::System.Runtime.CompilerServices.MethodImpl(global::System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]").NewLine();
        builder.Indent().Append("private static int __DictionaryItemHash<__TKey, __TValue>(global::System.Collections.Generic.KeyValuePair<__TKey, __TValue> item)").NewLine();
        builder.Indent().Append("    where __TKey : notnull =>").NewLine();
        builder.Indent().Append("    !global::System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<__TValue>() && (default(__TValue) is global::System.IEquatable<__TValue> or global::System.Enum)").NewLine();
        builder.Indent().Append("        ? global::System.HashCode.Combine(item.Key, item.Value)").NewLine();
        builder.Indent().Append("        : global::System.HashCode.Combine(item.Key);").NewLine();
    }

    private static void BuildDictionaryHash(SourceBuilder builder)
    {
        builder.NewLine();
        builder.Indent().Append("private static int __DictionaryHash<__TKey, __TValue>(global::System.Collections.Generic.Dictionary<__TKey, __TValue> source)").NewLine();
        builder.Indent().Append("    where __TKey : notnull").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (source.GetType() != typeof(global::System.Collections.Generic.Dictionary<__TKey, __TValue>))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return __DictionaryHash((global::System.Collections.Generic.IEnumerable<global::System.Collections.Generic.KeyValuePair<__TKey, __TValue>>)source);").NewLine();
        builder.EndScope();
        builder.Indent().Append("var hash = 0;").NewLine();
        builder.Indent().Append("if (source.Count == 0)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return hash;").NewLine();
        builder.EndScope();
        builder.Indent().Append("var items = source.GetEnumerator();").NewLine();
        builder.Indent().Append("while (items.MoveNext())").NewLine();
        builder.BeginScope();
        builder.Indent().Append("hash = unchecked(hash + __DictionaryItemHash(items.Current));").NewLine();
        builder.EndScope();
        builder.Indent().Append("return hash;").NewLine();
        builder.EndScope();
    }

    private static void BuildUnorderedEqual(SourceBuilder builder)
    {
        builder.NewLine();
        builder.Indent().Append("private static bool __UnorderedEqualOrBothNull<__T>(").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerable<__T>? a,").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerable<__T>? b)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (global::System.Object.ReferenceEquals(a, b))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return true;").NewLine();
        builder.EndScope();
        builder.Indent().Append("if ((a is null) || (b is null))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("if ((a.GetType() == typeof(global::System.Collections.Generic.HashSet<__T>)) && (b.GetType() == typeof(global::System.Collections.Generic.HashSet<__T>)))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return __HashSetEqual((global::System.Collections.Generic.HashSet<__T>)a, (global::System.Collections.Generic.HashSet<__T>)b);").NewLine();
        builder.EndScope();
        builder.Indent().Append("using var left = a.GetEnumerator();").NewLine();
        builder.Indent().Append("using var right = b.GetEnumerator();").NewLine();
        builder.Indent().Append("while (left.MoveNext())").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (!right.MoveNext())").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("if (!global::System.Collections.Generic.EqualityComparer<__T>.Default.Equals(left.Current, right.Current))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return __UnorderedRestEqual(left, right, 0);").NewLine();
        builder.EndScope();
        builder.EndScope();
        builder.Indent().Append("return !right.MoveNext();").NewLine();
        builder.EndScope();
        builder.NewLine();
        builder.Indent().Append("private static bool __HashSetEqual<__T>(").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.HashSet<__T> a,").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.HashSet<__T> b)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (a.Count != b.Count)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("if (a.Count == 0)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return true;").NewLine();
        builder.EndScope();
        builder.Indent().Append("var left = a.GetEnumerator();").NewLine();
        builder.Indent().Append("var right = b.GetEnumerator();").NewLine();
        builder.Indent().Append("for (var rest = a.Count; left.MoveNext() && right.MoveNext(); rest--)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (!global::System.Collections.Generic.EqualityComparer<__T>.Default.Equals(left.Current, right.Current))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (!__CanLookUp(a.Comparer) || !__CanLookUp(b.Comparer))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return __UnorderedRestEqual(left, right, rest);").NewLine();
        builder.EndScope();
        builder.Indent().Append("do").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (!a.Contains(right.Current))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.EndScope();
        builder.Indent().Append("while (right.MoveNext());").NewLine();
        builder.Indent().Append("return true;").NewLine();
        builder.EndScope();
        builder.EndScope();
        builder.Indent().Append("return true;").NewLine();
        builder.EndScope();
    }

    private static void BuildUnorderedHash(SourceBuilder builder)
    {
        builder.NewLine();
        builder.Indent().Append("private static int __UnorderedHash<__T>(global::System.Collections.Generic.IEnumerable<__T> source)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var hash = 0;").NewLine();
        builder.Indent().Append("foreach (var item in source)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("hash = unchecked(hash + (item is null ? 0 : global::System.Collections.Generic.EqualityComparer<__T>.Default.GetHashCode(item)));").NewLine();
        builder.EndScope();
        builder.Indent().Append("return hash;").NewLine();
        builder.EndScope();
    }

    private static void BuildHashSetHash(SourceBuilder builder)
    {
        builder.NewLine();
        builder.Indent().Append("private static int __UnorderedHash<__T>(global::System.Collections.Generic.HashSet<__T> source)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (source.GetType() != typeof(global::System.Collections.Generic.HashSet<__T>))").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return __UnorderedHash((global::System.Collections.Generic.IEnumerable<__T>)source);").NewLine();
        builder.EndScope();
        builder.Indent().Append("var hash = 0;").NewLine();
        builder.Indent().Append("if (source.Count == 0)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return hash;").NewLine();
        builder.EndScope();
        builder.Indent().Append("var items = source.GetEnumerator();").NewLine();
        builder.Indent().Append("while (items.MoveNext())").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var item = items.Current;").NewLine();
        builder.Indent().Append("hash = unchecked(hash + (item is null ? 0 : global::System.Collections.Generic.EqualityComparer<__T>.Default.GetHashCode(item)));").NewLine();
        builder.EndScope();
        builder.Indent().Append("return hash;").NewLine();
        builder.EndScope();
    }

    private static void BuildUnorderedRestEqual(SourceBuilder builder)
    {
        builder.NewLine();
        builder.Indent().Append("private static bool __UnorderedRestEqual<__T>(").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerator<__T> left,").NewLine();
        builder.Indent().Append("    global::System.Collections.Generic.IEnumerator<__T> right,").NewLine();
        builder.Indent().Append("    int capacity)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var counts = new global::System.Collections.Generic.Dictionary<global::System.ValueTuple<__T>, int>(capacity);").NewLine();
        builder.Indent().Append("var balance = 0;").NewLine();
        builder.Indent().Append("do").NewLine();
        builder.BeginScope();
        builder.Indent().Append("global::System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(counts, new(left.Current), out _)++;").NewLine();
        builder.Indent().Append("balance++;").NewLine();
        builder.EndScope();
        builder.Indent().Append("while (left.MoveNext());").NewLine();
        builder.Indent().Append("do").NewLine();
        builder.BeginScope();
        builder.Indent().Append("ref var count = ref global::System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(counts, new(right.Current), out _);").NewLine();
        builder.Indent().Append("if (count == 0)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return false;").NewLine();
        builder.EndScope();
        builder.Indent().Append("count--;").NewLine();
        builder.Indent().Append("balance--;").NewLine();
        builder.EndScope();
        builder.Indent().Append("while (right.MoveNext());").NewLine();
        builder.Indent().Append("return balance == 0;").NewLine();
        builder.EndScope();
    }

    private static void BuildCanLookUp(SourceBuilder builder)
    {
        builder.NewLine();
        builder.Indent().Append("private static bool __CanLookUp<__T>(global::System.Collections.Generic.IEqualityComparer<__T> comparer) =>").NewLine();
        builder.Indent().Append("    (!global::System.Runtime.CompilerServices.RuntimeHelpers.IsReferenceOrContainsReferences<__T>() || (typeof(__T) == typeof(string))) &&").NewLine();
        builder.Indent().Append("    (global::System.Object.ReferenceEquals(comparer, global::System.Collections.Generic.EqualityComparer<__T>.Default) || global::System.Object.ReferenceEquals(comparer, global::System.StringComparer.Ordinal));").NewLine();
    }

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
        string? SegmentElementTypeName);

    private sealed record TypeModel(
        string Namespace,
        EquatableArray<ContainingTypeModel> ContainingTypes,
        string ClassName,
        string Keyword,
        bool IsValueType,
        bool IsRefLike,
        bool IsRecord,
        bool IsSealed,
        EquatableArray<BaseTypeModel> OverridableBaseTypes,
        bool GenerateOperators,
        EquatableArray<PropertyModel> Properties,
        bool IsUnsafe,
        string HintName,
        string DisplayName) : IGeneratedType;
}
