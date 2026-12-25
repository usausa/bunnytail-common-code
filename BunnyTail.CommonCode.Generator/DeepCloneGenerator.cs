namespace BunnyTail.CommonCode.Generator;

using System;
using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using SourceGenerateHelper;

[Generator]
public sealed class DeepCloneGenerator : IIncrementalGenerator
{
    // ReSharper disable InconsistentNaming
    private const string GenerateAttributeName = "BunnyTail.CommonCode.GenerateDeepCloneAttribute";
    private const string ShallowCloneAttributeName = "BunnyTail.CommonCode.ShallowCloneAttribute";
    private const string IgnoreCloneAttributeName = "BunnyTail.CommonCode.IgnoreCloneAttribute";
    private const string IDeepCloneableName = "BunnyTail.CommonCode.IDeepCloneable`1";
    private const string CompilerGeneratedAttributeName = "System.Runtime.CompilerServices.CompilerGeneratedAttribute";
    // ReSharper restore InconsistentNaming

    private const int MaxNestingDepth = 8;

    private static readonly ConditionalWeakTable<Compilation, ConcurrentDictionary<ISymbol, CloneTarget>> CloneTargets = new();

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
            .SelectMany(static (x, _) => GeneratedTypes.SelectDiagnostics(x, "GenerateDeepClone").Distinct()));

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

        if (syntax is UnionDeclarationSyntax)
        {
            return Results.Error<TypeModel>(new DiagnosticInfo(Diagnostics.DeepCloneUnion, syntax.Identifier.GetLocation(), symbol.Name));
        }

        if (!context.CanAddPartialDeclaration())
        {
            return Results.Error<TypeModel>(new DiagnosticInfo(Diagnostics.DeepCloneInvalidTypeDefinition, syntax.Identifier.GetLocation(), symbol.Name));
        }

        if (symbol.IsRefLikeType)
        {
            return Results.Error<TypeModel>(new DiagnosticInfo(Diagnostics.DeepCloneRefStruct, syntax.Identifier.GetLocation(), symbol.Name));
        }

        // Check whether IDeepCloneable<T> is implemented
        var implementsDeepCloneable = symbol.AllInterfaces.Any(static x => x.HasFullyQualifiedMetadataName(IDeepCloneableName));
        if (!implementsDeepCloneable)
        {
            return Results.Error<TypeModel>(new DiagnosticInfo(Diagnostics.DeepCloneNotImplementIDeepCloneable, syntax.Identifier.GetLocation(), symbol.Name));
        }

        var ns = String.IsNullOrEmpty(symbol.ContainingNamespace.Name) ? string.Empty : symbol.ContainingNamespace.ToDisplayString();

        var containingTypes = symbol.GetContainingTypes()
            .Select(static x => new ContainingTypeModel(x.GetDeclarationName(), x.GetDeclarationKeyword()))
            .ToArray();

        var compilation = context.SemanticModel.Compilation;
        var target = GetCloneTarget(symbol, compilation);
        var creation = target.Creation;
        var createsNew = creation is CloneCreation.New or CloneCreation.Abstract;
        var copiesFields = (creation == CloneCreation.MemberwiseClone) || ((creation == CloneCreation.With) && !HasCustomCopyConstructor(symbol));
        var members = new List<MemberModel>(target.Members.Count);
        var accessorTypes = new List<INamedTypeSymbol>();
        var accessorNames = new HashSet<string>(StringComparer.Ordinal);
        var diagnostics = new List<DiagnosticInfo>();
        var allowsUnsafe = PointerTypes.AllowsUnsafe(compilation);
        var isUnsafe = false;
        foreach (var member in target.Members)
        {
            var strategy = GetCloneStrategy(member, symbol, compilation);
            if ((strategy == CloneStrategy.Ignore) && createsNew && !member.IsRequired)
            {
                continue;
            }

            var access = GetWriteAccess(member, creation, out var memberName);
            var isFilled = createsNew && (strategy == CloneStrategy.List) && (access != WriteAccess.Assignment);
            if ((access == WriteAccess.None) && !isFilled)
            {
                continue;
            }

            var isCopied = copiesFields && (strategy is CloneStrategy.Direct or CloneStrategy.Shallow or CloneStrategy.Unknown or CloneStrategy.Reference);
            var isCloned = !isCopied && (strategy != CloneStrategy.Reference);
            var accessor = isCloned && (access is WriteAccess.Setter or WriteAccess.Field)
                ? GetAccessor(member, symbol, compilation, access == WriteAccess.Field, memberName, accessorTypes, accessorNames)
                : null;
            var isWritten = isCloned && ((accessor is not null) || (isFilled && member.IsNamed) || ((access == WriteAccess.Assignment) && IsAssignable(member, allowsUnsafe)));

            // Reference types with no known deep-clone method fall back to a shallow copy, but notify the user via a diagnostic
            var isNotCloned = !isCopied && !isWritten;
            if ((isNotCloned || (strategy is CloneStrategy.Unknown or CloneStrategy.Reference)) && IsReported(member, symbol, compilation))
            {
                diagnostics.Add(new DiagnosticInfo(
                    isNotCloned ? Diagnostics.DeepCloneMemberNotCloned : Diagnostics.DeepCloneMemberShared,
                    GetLocation(member.Symbol, syntax, compilation),
                    member.Name,
                    (isNotCloned ? member.Symbol.ContainingType : member.Type).ToDisplayString()));
            }

            if (isWritten)
            {
                members.Add(new MemberModel(
                    member.Name,
                    strategy is CloneStrategy.Array or CloneStrategy.List
                        ? member.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable)
                        : string.Empty,
                    strategy,
                    GetWriteStep(member, strategy, creation, access, isFilled),
                    member.IsNamed,
                    (access != WriteAccess.Field) && member.IsReadFromBase,
                    accessor));
                isUnsafe = isUnsafe || (allowsUnsafe && (PointerTypes.ContainsPointer(member.Type) || ((accessor is not null) && PointerTypes.ContainsPointer(member.Symbol.ContainingType))));
            }
        }

        if (creation == CloneCreation.Abstract)
        {
            members.Clear();
            accessorTypes.Clear();
        }

        var className = symbol.GetDeclarationName();
        return new Result<TypeModel>(
            new TypeModel(
                ns,
                new EquatableArray<ContainingTypeModel>(containingTypes),
                className,
                symbol.GetDeclarationKeyword(),
                symbol.IsValueType,
                creation,
                GetMethodModifier(symbol, creation),
                new EquatableArray<MemberModel>(members),
                new EquatableArray<string>(accessorTypes.Select(static x => GetTypeParameterList(x))),
                isUnsafe,
                HintNameBuilder.BuildFromType(symbol, "DeepClone"),
                symbol.ToDisplayString()),
            new EquatableArray<DiagnosticInfo>(diagnostics));
    }

    private static CloneTarget GetCloneTarget(INamedTypeSymbol symbol, Compilation compilation)
    {
        var targets = CloneTargets.GetValue(compilation, static _ => new ConcurrentDictionary<ISymbol, CloneTarget>(SymbolEqualityComparer.Default));
        if (!targets.TryGetValue(symbol, out var target))
        {
            var creation = GetCreation(symbol);
            target = targets.GetOrAdd(symbol, new CloneTarget(creation, CloneMemberCollector.GetMembers(symbol, creation, compilation)));
        }

        return target;
    }

    private static CloneCreation GetCreation(INamedTypeSymbol symbol)
    {
        if (symbol.IsRecord || symbol.IsValueType)
        {
            return CloneCreation.With;
        }

        if (symbol.IsAbstract)
        {
            return CloneCreation.Abstract;
        }

        var constructors = symbol.InstanceConstructors
            .Where(static x => x.Parameters.All(static y => y.IsOptional || y.IsParams) && !(MemberCollector.CanBeObsolete(x) && MemberCollector.IsObsoleteError(x, x.ContainingType)))
            .ToArray();
        return (constructors.Length == 1) || constructors.Any(static x => x.Parameters.IsEmpty) ? CloneCreation.New : CloneCreation.MemberwiseClone;
    }

    private static bool HasCustomCopyConstructor(INamedTypeSymbol symbol)
    {
        for (var type = symbol; type is { IsValueType: false }; type = type.BaseType)
        {
            if (type.InstanceConstructors.Any(static x => (x.Parameters.Length == 1) &&
                                                          SymbolEqualityComparer.Default.Equals(x.Parameters[0].Type, x.ContainingType) &&
                                                          !x.IsImplicitlyDeclared &&
                                                          !x.HasAttribute(CompilerGeneratedAttributeName)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsAssignable(CloneMember member, bool allowsUnsafe) =>
        (member.Symbol is not IFieldSymbol field) ||
        (!field.IsFixedSizeBuffer && (allowsUnsafe || !PointerTypes.ContainsPointer(member.Type)));

    private static bool IsReported(CloneMember member, INamedTypeSymbol symbol, Compilation compilation) =>
        SymbolEqualityComparer.Default.Equals(member.Symbol.ContainingType, symbol) ||
        (!member.Symbol.ContainingType.HasAttribute(GenerateAttributeName) &&
         !member.Any(x => (x is IPropertySymbol { DeclaredAccessibility: Accessibility.Public, SetMethod: { } setter }) && compilation.IsSymbolAccessibleWithin(setter, symbol)));

    private static WriteStep GetWriteStep(CloneMember member, CloneStrategy strategy, CloneCreation creation, WriteAccess access, bool isFilled)
    {
        if (isFilled)
        {
            return WriteStep.Fill;
        }

        if ((access == WriteAccess.Assignment) &&
            ((member.Symbol is IPropertySymbol { SetMethod.IsInitOnly: true }) || (member.IsRequired && (creation == CloneCreation.New))))
        {
            return WriteStep.Initializer;
        }

        return member.Symbol switch
        {
            IPropertySymbol when access == WriteAccess.Assignment => WriteStep.Property,
            IPropertySymbol when access == WriteAccess.Setter => WriteStep.Setter,
            IFieldSymbol { IsReadOnly: false } field when (!field.IsImplicitlyDeclared || (field.AssociatedSymbol is not null)) && IsRestored(member.Type, strategy, creation) => WriteStep.Field,
            _ => WriteStep.Storage
        };
    }

    private static bool IsRestored(ITypeSymbol type, CloneStrategy strategy, CloneCreation creation) =>
        strategy switch
        {
            CloneStrategy.Direct => type.IsUnmanagedType || (type.SpecialType == SpecialType.System_String),
            CloneStrategy.List => creation == CloneCreation.New,
            CloneStrategy.Shallow or CloneStrategy.Unknown => true,
            _ => false
        };

    private static WriteAccess GetWriteAccess(CloneMember member, CloneCreation creation, out string memberName)
    {
        switch (member.Symbol)
        {
            case IFieldSymbol field:
                memberName = field.MetadataName;
                return member.IsNamed && !field.IsReadOnly ? WriteAccess.Assignment : WriteAccess.Field;

            case IEventSymbol e:
                memberName = e.MetadataName;
                return member.IsNamed ? WriteAccess.Assignment : CloneMemberCollector.GetFieldAccess(e.OriginalDefinition, memberName, e.OriginalDefinition.AddMethod!);

            case IPropertySymbol { SetMethod: { } setter }:
                memberName = setter.MetadataName;
                return member.IsWritable && !(setter.IsInitOnly && (creation == CloneCreation.MemberwiseClone))
                    ? WriteAccess.Assignment
                    : WriteAccess.Setter;

            default:
                return CloneMemberCollector.GetWriteAccess((IPropertySymbol)member.Symbol, out memberName);
        }
    }

    private static AccessorModel? GetAccessor(CloneMember member, INamedTypeSymbol symbol, Compilation compilation, bool isField, string memberName, List<INamedTypeSymbol> accessorTypes, HashSet<string> accessorNames)
    {
        var type = member.Symbol.ContainingType;
        var memberType = member.Type;
        var typeArguments = GetTypeArguments(type).ToArray();
        if (!typeArguments.Append(memberType).All(x => CanBeWritten(x, symbol, compilation, true)))
        {
            return null;
        }

        var typeIndex = -1;
        if ((typeArguments.Length > 0) && !SymbolEqualityComparer.Default.Equals(type, symbol))
        {
            type = type.OriginalDefinition;
            memberType = CloneMemberCollector.GetMemberType(member.Symbol.OriginalDefinition);
            var typeParameters = GetTypeArguments(type).Cast<ITypeParameterSymbol>().ToArray();
            if ((typeParameters.Select(static x => x.Name).Distinct().Count() != typeParameters.Length) ||
                !typeParameters.SelectMany(static x => x.ConstraintTypes).Append(type).All(x => CanBeWritten(x, compilation.Assembly, compilation, false)) ||
                !CanBeWritten(memberType, compilation.Assembly, compilation, true))
            {
                return null;
            }

            typeIndex = accessorTypes.FindIndex(x => SymbolEqualityComparer.Default.Equals(x, type));
            if (typeIndex < 0)
            {
                typeIndex = accessorTypes.Count;
                accessorTypes.Add(type);
            }
        }

        var name = member.Name;
        for (var i = 1; !accessorNames.Add(name); i++)
        {
            name = member.Name + "_" + i.ToString(CultureInfo.InvariantCulture);
        }

        return new AccessorModel(
            name,
            isField,
            memberName,
            type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable),
            (isField ? memberType.WithNullableAnnotation(NullableAnnotation.NotAnnotated) : memberType).ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable),
            typeIndex,
            String.Join(", ", typeArguments.Select(static x => x.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable))),
            PointerTypes.NeedsUnsafe(memberType, compilation));
    }

    private static bool CanBeWritten(ITypeSymbol type, ISymbol within, Compilation compilation, bool isInUnsafe) =>
        (type.CanBeNamedWithin(within, compilation) || (isInUnsafe && CanBeNamedInUnsafe(type, within, compilation))) &&
        !type.ContainsType(x => (x.TypeKind == TypeKind.Error) || ((x.SpecialType == SpecialType.None) && MemberCollector.CanBeObsolete(x) && MemberCollector.IsObsoleteError(x, within)));

    private static bool CanBeNamedInUnsafe(ITypeSymbol type, ISymbol within, Compilation compilation) =>
        PointerTypes.AllowsUnsafe(compilation) &&
        !type.ContainsType(x => (x is INamedTypeSymbol) && !x.OriginalDefinition.CanBeNamedWithin(within, compilation));

    private static IEnumerable<ITypeSymbol> GetTypeArguments(INamedTypeSymbol type) =>
        type.ContainingType is null ? type.TypeArguments : GetTypeArguments(type.ContainingType).Concat(type.TypeArguments);

    private static string GetTypeParameterList(INamedTypeSymbol type)
    {
        var typeParameters = GetTypeArguments(type).Cast<ITypeParameterSymbol>().ToImmutableArray();
        return "<" + String.Join(", ", typeParameters.Select(static x => CSharpIdentifier.Escape(x.Name))) + ">" +
               typeParameters.GetConstraintClauses();
    }

    private static Location GetLocation(ISymbol member, TypeDeclarationSyntax syntax, Compilation compilation) =>
        SymbolEqualityComparer.Default.Equals(member.ContainingAssembly, compilation.Assembly)
            ? member.Locations.FirstOrDefault() ?? syntax.GetLocation()
            : syntax.Identifier.GetLocation();

    private static CloneStrategy GetCloneStrategy(CloneMember member, INamedTypeSymbol symbol, Compilation compilation)
    {
        if (member.Symbol is IEventSymbol)
        {
            return CloneStrategy.Ignore;
        }

        if (member.HasAttribute(IsIgnoredOrShallow))
        {
            return member.HasAttribute(IsIgnored) ? CloneStrategy.Ignore : CloneStrategy.Shallow;
        }

        var strategy = GetCloneStrategy(member.Type, compilation);
        var isReference = strategy switch
        {
            CloneStrategy.Direct => !member.IsPublic && (member.Symbol is not IFieldSymbol { IsFixedSizeBuffer: true }) && IsHandle(member.Type),
            CloneStrategy.DeepClone => !member.Any(static x => x is IPropertySymbol { DeclaredAccessibility: Accessibility.Public, SetMethod: not null }) &&
                                       CanReferTo(member.Type, symbol, compilation),
            CloneStrategy.Unknown => !member.IsPublic && (member.Type is not ITypeParameterSymbol { IsReferenceType: false }),
            _ => false
        };
        if (!isReference)
        {
            return strategy;
        }

        return member.IsRequired ? CloneStrategy.Unknown : CloneStrategy.Reference;
    }

    private static bool IsIgnored(ISymbol symbol) =>
        MemberCollector.HasEffectiveAttribute(symbol, IgnoreCloneAttributeName);

    private static bool IsIgnoredOrShallow(ISymbol symbol) =>
        IsIgnored(symbol) || MemberCollector.HasEffectiveAttribute(symbol, ShallowCloneAttributeName);

    private static CloneStrategy GetCloneStrategy(ITypeSymbol typeSymbol, Compilation compilation)
    {
        if (typeSymbol.IsValueType || (typeSymbol.SpecialType == SpecialType.System_String))
        {
            return CloneStrategy.Direct;
        }

        if (typeSymbol is IArrayTypeSymbol array)
        {
            return array.IsSZArray && IsInvariantElement(array.ElementType) ? CloneStrategy.InvariantArray : CloneStrategy.Array;
        }

        if (IsList(typeSymbol))
        {
            return CloneStrategy.List;
        }

        return IsDeepCloneable(typeSymbol, compilation) ? CloneStrategy.DeepClone : CloneStrategy.Unknown;
    }

    private static bool IsInvariantElement(ITypeSymbol type) =>
        type.TypeKind switch
        {
            TypeKind.Struct or TypeKind.Enum => true,
            TypeKind.Class => type.IsSealed,
            TypeKind.TypeParameter => type.IsValueType,
            _ => false
        };

    private static bool IsHandle(ITypeSymbol type) =>
        type switch
        {
            INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable => IsHandle(nullable.TypeArguments[0]),
            _ => PointerTypes.IsPointer(type) ||
                 (type.SpecialType is SpecialType.System_IntPtr or SpecialType.System_UIntPtr) ||
                 (type.Name.EndsWith("GCHandle", StringComparison.Ordinal) && (type.ContainingNamespace?.ToDisplayString() == "System.Runtime.InteropServices"))
        };

    private static bool CanReferTo(ITypeSymbol type, INamedTypeSymbol symbol, Compilation compilation)
    {
        var visited = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var types = new Stack<ITypeSymbol>();
        types.Push(type);
        while (types.Count > 0)
        {
            var current = types.Pop();
            if (!visited.Add(current))
            {
                continue;
            }

            if (IsConvertible(current, symbol, compilation) || (GetNestingDepth(current) > MaxNestingDepth))
            {
                return true;
            }

            if (current is INamedTypeSymbol named)
            {
                foreach (var followed in GetFollowedTypes(GetCloneTarget(named, compilation), compilation))
                {
                    types.Push(followed);
                }
            }
        }

        return false;
    }

    private static bool IsConvertible(ITypeSymbol type, INamedTypeSymbol symbol, Compilation compilation) =>
        type is INamedTypeSymbol { TypeKind: TypeKind.Class } named
            ? CloneMemberCollector.IsSameOrBase(named, symbol) || CloneMemberCollector.IsSameOrBase(symbol, named)
            : compilation.ClassifyCommonConversion(symbol, type).IsImplicit || compilation.ClassifyCommonConversion(type, symbol).IsImplicit;

    private static int GetNestingDepth(ITypeSymbol type) =>
        type switch
        {
            IArrayTypeSymbol array => GetNestingDepth(array.ElementType) + 1,
            INamedTypeSymbol named => GetTypeArguments(named).Select(GetNestingDepth).DefaultIfEmpty(-1).Max() + 1,
            _ => 0
        };

    private static ITypeSymbol[] GetFollowedTypes(CloneTarget target, Compilation compilation) =>
        target.FollowedTypes ??= target.Members
            .Where(x => (GetCloneStrategy(x.Type, compilation) == CloneStrategy.DeepClone) && !x.HasAttribute(IsIgnoredOrShallow))
            .Select(static x => x.Type)
            .ToArray();

    private static bool IsDeepCloneable(ITypeSymbol type, Compilation compilation) =>
        GetInterfaces(type).Any(x => x.HasFullyQualifiedMetadataName(IDeepCloneableName) &&
                                     compilation.ClassifyCommonConversion(x.TypeArguments[0], type).IsImplicit);

    private static IEnumerable<INamedTypeSymbol> GetInterfaces(ITypeSymbol type) =>
        type switch
        {
            ITypeParameterSymbol typeParameter => typeParameter.ConstraintTypes.SelectMany(GetInterfaces),
            INamedTypeSymbol { TypeKind: TypeKind.Interface } named => named.AllInterfaces.Add(named),
            _ => type.AllInterfaces
        };

    private static bool IsList(ITypeSymbol type) =>
        type.HasFullyQualifiedMetadataName("System.Collections.Generic.List`1");

    private static string GetMethodModifier(INamedTypeSymbol symbol, CloneCreation creation)
    {
        if (symbol.IsValueType)
        {
            return string.Empty;
        }

        var isAbstract = creation == CloneCreation.Abstract;
        var modifier = isAbstract ? "abstract " : symbol.IsSealed ? string.Empty : "virtual ";
        var overrideModifier = isAbstract ? "override abstract " : "override ";
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            var existing = current.GetMembers("DeepClone")
                .OfType<IMethodSymbol>()
                .FirstOrDefault(static x => (x.Arity == 0) && (x.Parameters.Length == 0) && (x.DeclaredAccessibility != Accessibility.Private));
            if (existing is not null)
            {
                return (existing.IsVirtual || existing.IsOverride || existing.IsAbstract) && !existing.IsSealed ? overrideModifier : "new " + modifier;
            }

            if (current.HasAttribute(GenerateAttributeName))
            {
                return overrideModifier;
            }
        }

        return modifier;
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
        var members = type.Members.OrderBy(static x => x.Step).ToArray();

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
            .Append(type.ClassName)
            .NewLine();
        builder.BeginScope();

        // DeepClone()
        builder.Indent()
            .Append("public ")
            .Append(type.Modifier)
            .Append(type.ClassName)
            .Append(" DeepClone()");
        if (type.Creation == CloneCreation.Abstract)
        {
            builder.Append(";").NewLine();
        }
        else
        {
            builder.NewLine();
            BuildDeepClone(builder, type, members);
        }

        builder.EndScope(); // class

        for (var i = 0; i < containingTypes.Count; i++)
        {
            builder.EndScope();
        }

        for (var i = 0; i < type.AccessorTypes.Count; i++)
        {
            builder.NewLine();
            builder.Indent().Append("file static class ").Append(GetAccessorTypeName(i)).Append(type.AccessorTypes[i]).NewLine();
            builder.BeginScope();
            foreach (var member in members.Where(x => x.Accessor?.TypeIndex == i))
            {
                BuildAccessor(builder, member.Accessor!, "public static extern ", string.Empty);
            }

            builder.EndScope();
        }
    }

    private static void BuildDeepClone(SourceBuilder builder, TypeModel type, MemberModel[] members)
    {
        PointerTypes.BeginBody(builder, type.IsUnsafe);

        builder.Indent().Append("var clone = ").Append(type.Creation switch
        {
            CloneCreation.With => "this with",
            CloneCreation.MemberwiseClone => "(" + type.ClassName + ")this.MemberwiseClone()",
            _ => "new " + type.ClassName
        });

        var hasInit = false;
        foreach (var member in members.Where(static x => x.Step == WriteStep.Initializer))
        {
            if (!hasInit)
            {
                builder.NewLine();
                builder.Indent().Append("{").NewLine();
                builder.IndentLevel++;
                hasInit = true;
            }

            var name = CSharpIdentifier.Escape(member.Name);
            builder.Indent().Append(name).Append(" = ");
            BuildCloneExpression(builder, member, GetReceiver(member) + "." + name);
            builder.Append(",").NewLine();
        }

        if (hasInit)
        {
            builder.IndentLevel--;
            builder.Indent().Append("};").NewLine();
        }
        else
        {
            builder.Append(type.Creation switch
            {
                CloneCreation.With => " { };",
                CloneCreation.New => "();",
                _ => ";"
            }).NewLine();
        }

        foreach (var member in members.Where(static x => x.Step is not (WriteStep.Initializer or WriteStep.Fill)))
        {
            BuildAssignment(builder, member, type.IsValueType);
        }

        var lists = members.Where(static x => x.Step == WriteStep.Fill).ToArray();
        for (var i = 0; i < lists.Length; i++)
        {
            BuildFill(builder, lists[i], i.ToString(CultureInfo.InvariantCulture));
        }

        builder.Indent().Append("return clone;").NewLine();

        foreach (var member in members.Where(static x => (x.Step == WriteStep.Fill) && (x.Accessor is not null)))
        {
            builder.NewLine();
            builder.Indent()
                .Append("static void __Clone").Append(member.Accessor!.Name)
                .Append("(").Append(type.ClassName).Append(" source, ").Append(type.ClassName).Append(" clone) => ");
            BuildAccessorCall(builder, member, member.Accessor, "clone", "source");
            builder.Append(";").NewLine();
        }

        foreach (var member in members.Where(static x => x.Accessor is { TypeIndex: < 0 }))
        {
            builder.NewLine();
            BuildAccessor(builder, member.Accessor!, "static extern ", type.IsValueType ? "ref " : string.Empty);
        }

        if (members.Any(static x => x.Strategy == CloneStrategy.InvariantArray))
        {
            builder.NewLine();
            BuildCopyArray(builder);
        }

        PointerTypes.EndBody(builder, type.IsUnsafe); // DeepClone method
    }

    private static void BuildAssignment(SourceBuilder builder, MemberModel member, bool isValueType)
    {
        builder.Indent();
        if (member.Accessor is null)
        {
            var name = CSharpIdentifier.Escape(member.Name);
            builder.Append("clone.").Append(name).Append(" = ");
            BuildCloneExpression(builder, member, GetReceiver(member) + "." + name);
        }
        else
        {
            BuildAccessorCall(builder, member, member.Accessor, isValueType ? "ref clone" : "clone", isValueType && member.Accessor.IsField ? "ref clone" : GetReceiver(member));
        }

        builder.Append(";").NewLine();
    }

    private static string GetReceiver(MemberModel member) =>
        member.IsReadFromBase ? "base" : "this";

    private static void BuildFill(SourceBuilder builder, MemberModel member, string suffix)
    {
        var name = CSharpIdentifier.Escape(member.Name);
        var source = "source" + suffix;
        var target = "target" + suffix;
        builder.Indent()
            .Append("if ((").Append(member.IsNamed ? "this." + name : GetAccessorExpression(member.Accessor!) + "(this)").Append(" is { } ").Append(source)
            .Append(") && (").Append(member.IsNamed ? "clone." + name : GetAccessorExpression(member.Accessor!) + "(clone)").Append(" is { } ").Append(target)
            .Append(") && (").Append(source).Append(" != ").Append(target).Append("))")
            .NewLine();
        builder.BeginScope();
        builder.Indent().Append(target).Append(".Clear();").NewLine();
        builder.Indent().Append(target).Append(".AddRange(").Append(source).Append(");").NewLine();
        builder.EndScope();

        if (member.Accessor is not null)
        {
            builder.Indent().Append("else").NewLine();
            builder.BeginScope();
            builder.Indent().Append("__Clone").Append(member.Accessor.Name).Append("(this, clone);").NewLine();
            builder.EndScope();
        }
    }

    private static void BuildAccessor(SourceBuilder builder, AccessorModel accessor, string modifier, string refKind)
    {
        builder.Indent()
            .Append("[global::System.Runtime.CompilerServices.UnsafeAccessor(global::System.Runtime.CompilerServices.UnsafeAccessorKind.")
            .Append(accessor.IsField ? "Field" : "Method")
            .Append(", Name = ").Append(CSharpLiteral.Format(accessor.MemberName)).Append(")]")
            .NewLine();
        builder.Indent()
            .Append(modifier).AppendIf(accessor.IsUnsafe, "unsafe ").Append(accessor.IsField ? "ref " + accessor.ValueType + " __Field" : "void __Set").Append(accessor.Name)
            .Append("(").Append(refKind).Append(accessor.OwnerType).Append(" obj").Append(accessor.IsField ? string.Empty : ", " + accessor.ValueType + " value").Append(");")
            .NewLine();
    }

    private static void BuildAccessorCall(SourceBuilder builder, MemberModel member, AccessorModel accessor, string target, string source)
    {
        var expression = GetAccessorExpression(accessor);
        builder.Append(expression).Append("(").Append(target);
        if (accessor.IsField)
        {
            builder.Append(") = ");
            BuildCloneExpression(builder, member, expression + "(" + source + ")");
        }
        else
        {
            builder.Append(", ");
            BuildCloneExpression(builder, member, source + "." + CSharpIdentifier.Escape(member.Name));
            builder.Append(")");
        }
    }

    private static string GetAccessorExpression(AccessorModel accessor) =>
        (accessor.TypeIndex < 0 ? string.Empty : GetAccessorTypeName(accessor.TypeIndex) + "<" + accessor.TypeArguments + ">.") +
        (accessor.IsField ? "__Field" : "__Set") + accessor.Name;

    private static string GetAccessorTypeName(int index) =>
        "__DeepCloneAccessor" + index.ToString(CultureInfo.InvariantCulture);

    private static void BuildCopyArray(SourceBuilder builder)
    {
        builder.Indent().Append("static __T[] __CopyArray<__T>(__T[] source)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("var array = global::System.GC.AllocateUninitializedArray<__T>(source.Length);").NewLine();
        builder.Indent().Append("global::System.MemoryExtensions.AsSpan(source).CopyTo(array);").NewLine();
        builder.Indent().Append("return array;").NewLine();
        builder.EndScope();
    }

    private static void BuildCloneExpression(SourceBuilder builder, MemberModel member, string source)
    {
        if (member.Strategy is CloneStrategy.DeepClone or CloneStrategy.InvariantArray or CloneStrategy.Array or CloneStrategy.List)
        {
            builder.Append(source).Append(" is null ? default! : ");
        }

        switch (member.Strategy)
        {
            case CloneStrategy.Ignore:
                builder.Append("default!");
                break;

            case CloneStrategy.DeepClone:
                builder.Append(source).Append(".DeepClone()");
                break;

            case CloneStrategy.InvariantArray:
                builder.Append("__CopyArray(").Append(source).Append(")");
                break;

            case CloneStrategy.Array:
                builder.Append("(").Append(member.TypeName).Append(")((global::System.Array)").Append(source).Append(").Clone()");
                break;

            case CloneStrategy.List:
                builder.Append("new ").Append(member.TypeName).Append("(").Append(source).Append(")");
                break;

            case CloneStrategy.Direct:
            case CloneStrategy.Shallow:
            default:
                builder.Append(source);
                break;
        }
    }

    // ------------------------------------------------------------
    // Model
    // ------------------------------------------------------------

    private enum WriteStep
    {
        Initializer,
        Storage,
        Property,
        Setter,
        Field,
        Fill
    }

    private enum CloneStrategy
    {
        Ignore,
        Direct,
        DeepClone,
        InvariantArray,
        Array,
        List,
        Shallow,
        Unknown,
        Reference
    }

    private sealed record CloneTarget(CloneCreation Creation, IReadOnlyList<CloneMember> Members)
    {
        public ITypeSymbol[]? FollowedTypes { get; set; }
    }

    private sealed record ContainingTypeModel(
        string ClassName,
        string Keyword);

    private sealed record MemberModel(
        string Name,
        string TypeName,
        CloneStrategy Strategy,
        WriteStep Step,
        bool IsNamed,
        bool IsReadFromBase,
        AccessorModel? Accessor);

    private sealed record AccessorModel(
        string Name,
        bool IsField,
        string MemberName,
        string OwnerType,
        string ValueType,
        int TypeIndex,
        string TypeArguments,
        bool IsUnsafe);

    private sealed record TypeModel(
        string Namespace,
        EquatableArray<ContainingTypeModel> ContainingTypes,
        string ClassName,
        string Keyword,
        bool IsValueType,
        CloneCreation Creation,
        string Modifier,
        EquatableArray<MemberModel> Members,
        EquatableArray<string> AccessorTypes,
        bool IsUnsafe,
        string HintName,
        string DisplayName) : IGeneratedType;
}
