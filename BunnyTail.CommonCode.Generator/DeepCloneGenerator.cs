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
        var usings = default(List<UsingInfo>?);
        var allowsUnsafe = PointerTypes.AllowsUnsafe(compilation);
        var isUnsafe = false;
        var hasLogic = target.Members.Exists(static x => x.HasAccessorLogic);
        var setsClones = default(bool?);
        var hasInitializerLogic = false;
        var lastLogic = default((WriteStep Step, int Index)?);
        foreach (var member in target.Members)
        {
            var strategy = GetCloneStrategy(member, symbol, compilation);
            var isInitialized = member.IsRequired && createsNew;
            var storage = member.HasAccessorLogic && IsStored(member, strategy) ? member.GetStorage() : null;
            if ((storage is null) || isInitialized || !AddMember(storage, member, GetStorageStrategy(storage, strategy, compilation), WriteStep.Storage))
            {
                AddMember(member, member, strategy, null);
                if ((storage is not null) && isInitialized)
                {
                    AddMember(storage, member, GetStorageStrategy(storage, strategy, compilation), WriteStep.Storage);
                }
            }
        }

        if (creation == CloneCreation.Abstract)
        {
            members.Clear();
            accessorTypes.Clear();
        }

        if (lastLogic is { } last)
        {
            foreach (var member in target.Members)
            {
                if (!copiesFields && (member.HasAccessorLogic || !member.IsInitOnly))
                {
                    continue;
                }

                var restored = member.HasAccessorLogic || member.IsInitOnly ? member.GetStorage() : member;
                if ((restored?.Symbol is IFieldSymbol or IPropertySymbol { SetMethod.IsInitOnly: false }) &&
                    ((restored.Symbol is not IFieldSymbol { IsReadOnly: true }) || hasInitializerLogic) &&
                    (GetCloneStrategy(member, symbol, compilation) is CloneStrategy.Direct or CloneStrategy.DeepClone) &&
                    IsRestored(restored.Type, CloneStrategy.Direct, creation))
                {
                    AddMember(restored, member, GetCloneStrategy(restored.Type, compilation), WriteStep.Restore);
                }
            }

            for (var i = 0; i < members.Count; i++)
            {
                var member = members[i];
                if (member.CanBeRestored && ((member.Step < last.Step) || ((member.Step == last.Step) && (i < last.Index))))
                {
                    members[i] = member with { NeedsRestore = true };
                }
            }
        }

        foreach (var type in accessorTypes)
        {
            if (GetTypeArguments(type).Cast<ITypeParameterSymbol>().Any(static x => x.ConstraintTypes.Any(GeneratedTypes.IsUndefined)))
            {
                GeneratedTypes.AddUsings(ref usings, compilation, type);
            }
        }

        var elementCopy = GetElementCopy(symbol, creation, out var elementOwner);
        if ((elementOwner is not null) && (elementCopy == ElementCopy.None))
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.DeepCloneElementsNotCloned, syntax.Identifier.GetLocation(), symbol.ToDisplayString(), elementOwner.ToDisplayString()));
        }
        else if (elementOwner is not null)
        {
            isUnsafe = isUnsafe || (allowsUnsafe && PointerTypes.ContainsPointer(elementOwner));
            if (GeneratedTypes.IsUndefined(elementOwner))
            {
                for (var type = symbol; type is not null; type = type.BaseType)
                {
                    GeneratedTypes.AddUsings(ref usings, compilation, type);
                }
            }
        }

        var className = symbol.GetDeclarationName();
        return new Result<TypeModel>(
            new TypeModel(
                ns,
                new EquatableArray<ContainingTypeModel>(containingTypes),
                className,
                symbol.GetDeclarationKeyword(),
                symbol.IsValueType,
                symbol.IsReadOnly,
                creation,
                elementCopy,
                elementCopy is ElementCopy.List or ElementCopy.Collection ? elementOwner!.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable) : string.Empty,
                lastLogic is not null,
                GetMethodModifier(symbol, creation),
                new EquatableArray<MemberModel>(members),
                new EquatableArray<string>(accessorTypes.Select(static x => GetTypeParameterList(x))),
                isUnsafe,
                HintNameBuilder.BuildFromType(symbol, "DeepClone"),
                symbol.ToDisplayString(),
                usings is null ? default : new EquatableArray<UsingInfo>(usings)),
            new EquatableArray<DiagnosticInfo>(diagnostics));

        bool IsStored(CloneMember member, CloneStrategy strategy) =>
            strategy switch
            {
                CloneStrategy.Direct => !copiesFields,
                CloneStrategy.Ignore when createsNew => false,
                CloneStrategy.DeepClone when member.Type.IsValueType => true,
                CloneStrategy.Unknown when member.Type.IsValueType => !copiesFields,
                CloneStrategy.Shallow or CloneStrategy.Unknown or CloneStrategy.Reference when copiesFields => false,
                _ => !(member.IsRequired && createsNew) && (member.Associated is IFieldSymbol field) && SymbolEqualityComparer.Default.Equals(field.Type, member.Type) &&
                     (WritesToShared(member, symbol, compilation, target, copiesFields) || (copiesFields && MayChangeShared(member, symbol, compilation, target)))
            };

        bool IsWrittenBeforeSetters(CloneMember member, CloneStrategy strategy) =>
            (strategy == CloneStrategy.Ignore) ||
            (hasLogic && !member.HasAccessorLogic && (strategy is CloneStrategy.Shallow or CloneStrategy.Unknown or CloneStrategy.Reference) && (setsClones ??= SetsClones(target, symbol, compilation)));

        bool AddMember(CloneMember member, CloneMember owner, CloneStrategy strategy, WriteStep? fixedStep)
        {
            if ((strategy == CloneStrategy.Ignore) && createsNew && !member.IsRequired)
            {
                return true;
            }

            var access = GetWriteAccess(member, creation, out var memberName);
            var isFilled = createsNew && (fixedStep is null) && (strategy == CloneStrategy.List) && (access != WriteAccess.Assignment) &&
                           ((access == WriteAccess.None) || !CloneMemberCollector.IsInitializedWithStatic(member.Symbol));
            if ((access == WriteAccess.None) && !isFilled)
            {
                return true;
            }

            var isCopied = copiesFields && (fixedStep is null) && (strategy is CloneStrategy.Direct or CloneStrategy.Shallow or CloneStrategy.Unknown or CloneStrategy.Reference);
            var isShared = !isCopied && member.HasAccessorLogic && (member.Associated is null) && WritesToShared(member, symbol, compilation, target, copiesFields);
            var isCloned = !isCopied && !isShared && (strategy != CloneStrategy.Reference);
            var accessor = isCloned && (access is WriteAccess.Setter or WriteAccess.Field)
                ? GetAccessor(member, symbol, compilation, access == WriteAccess.Field, memberName, accessorTypes, accessorNames)
                : null;
            var isWritten = isCloned && ((accessor is not null) || (isFilled && member.IsNamed) || ((access == WriteAccess.Assignment) && IsAssignable(member, allowsUnsafe)));
            if ((fixedStep is not null) && !isWritten)
            {
                return false;
            }

            // Reference types with no known deep-clone method fall back to a shallow copy, but notify the user via a diagnostic
            var isNotCloned = !isCopied && !isShared && !isWritten;
            if ((isNotCloned || (isShared && (strategy is not (CloneStrategy.Ignore or CloneStrategy.Direct))) || (strategy is CloneStrategy.Unknown or CloneStrategy.Reference) || ((strategy == CloneStrategy.Direct) && IsSourceValue(owner.Type, compilation) && HoldsShared(owner, symbol, compilation, target, copiesFields))) && IsReported(owner, symbol, compilation))
            {
                diagnostics.Add(new DiagnosticInfo(
                    isNotCloned ? Diagnostics.DeepCloneMemberNotCloned : Diagnostics.DeepCloneMemberShared,
                    GetLocation(owner.Symbol, syntax, compilation),
                    owner.Name,
                    (isNotCloned ? owner.Symbol.ContainingType : owner.Type).ToDisplayString()));
            }

            if (isWritten)
            {
                if ((accessor is not null) || (strategy is CloneStrategy.Array or CloneStrategy.List))
                {
                    GeneratedTypes.AddUsings(ref usings, compilation, symbol, member.Symbol, member.Type);
                    GeneratedTypes.AddUsings(ref usings, compilation, symbol, member.Symbol, member.Symbol.ContainingType);
                }

                var step = fixedStep ?? GetWriteStep(member, strategy, creation, access, isFilled, IsWrittenBeforeSetters(member, strategy));
                hasInitializerLogic = hasInitializerLogic || (member.HasAccessorLogic && (step == WriteStep.Initializer));
                var setsBeforeFill = (step == WriteStep.Fill) && member.HasAccessorLogic && (accessor is { IsField: false });
                if (setsBeforeFill)
                {
                    lastLogic = (WriteStep.Setter, Int32.MaxValue);
                }
                else if (member.HasAccessorLogic && (step is WriteStep.Initializer or WriteStep.Property or WriteStep.Setter) && ((lastLogic is null) || (step > lastLogic.Value.Step) || ((step == lastLogic.Value.Step) && (members.Count > lastLogic.Value.Index))))
                {
                    lastLogic = (step, members.Count);
                }

                members.Add(new MemberModel(
                    member.Name,
                    strategy is CloneStrategy.Array or CloneStrategy.List
                        ? member.Type.WithNullableAnnotation(NullableAnnotation.NotAnnotated).ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable)
                        : (strategy == CloneStrategy.DeepClone) && !member.Type.HasAttribute(GenerateAttributeName)
                            ? GetExplicitInterfaceName(member.Type, compilation)
                            : string.Empty,
                    GetValueStrategy(member.Type, strategy),
                    step,
                    member.IsNamed,
                    (access != WriteAccess.Field) && member.IsReadFromBase,
                    accessor,
                    hasLogic && !copiesFields && (strategy is CloneStrategy.Direct or CloneStrategy.DeepClone) && !member.HasAccessorLogic && IsRestored(member.Type, strategy, creation) &&
                    ((fixedStep is not null) || (step is WriteStep.Property or WriteStep.Setter) || ((step == WriteStep.Initializer) && !member.IsInitOnly)))
                {
                    SetsBeforeFill = setsBeforeFill
                });
                isUnsafe = isUnsafe || (allowsUnsafe && (PointerTypes.ContainsPointer(member.Type) || ((accessor is not null) && PointerTypes.ContainsPointer(member.Symbol.ContainingType))));
            }

            return true;
        }
    }

    private static CloneStrategy GetStorageStrategy(CloneMember storage, CloneStrategy strategy, Compilation compilation) =>
        storage.Type.IsValueType && (strategy is CloneStrategy.Direct or CloneStrategy.DeepClone) ? GetCloneStrategy(storage.Type, compilation) : strategy;

    private static CloneStrategy GetValueStrategy(ITypeSymbol type, CloneStrategy strategy) =>
        (strategy, type) switch
        {
            (CloneStrategy.DeepClone, { IsValueType: false }) => strategy,
            (CloneStrategy.DeepClone, INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T }) => CloneStrategy.DeepCloneNullable,
            (CloneStrategy.DeepClone, _) => CloneStrategy.DeepCloneValue,
            _ => strategy
        };

    private static string GetExplicitInterfaceName(ITypeSymbol type, Compilation compilation)
    {
        var value = GetValueType(type);
        var cloneable = GetInterfaces(value).First(x => IsDeepCloneableAs(x, value, compilation));
        return NeedsInterfaceCast(value, cloneable)
            ? cloneable.WithNullableAnnotation(ReferenceEquals(value, type) ? NullableAnnotation.None : NullableAnnotation.Annotated).ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable)
            : string.Empty;
    }

    private static bool NeedsInterfaceCast(ITypeSymbol type, INamedTypeSymbol cloneable)
    {
        if (type is ITypeParameterSymbol typeParameter)
        {
            if ((FindClassConstraint(typeParameter) is not { } constraint) || !constraint.AllInterfaces.Contains(cloneable, SymbolEqualityComparer.Default))
            {
                return HasOtherDeepCloneable(type, cloneable);
            }

            type = constraint;
        }

        return type.TypeKind == TypeKind.Interface
            ? type.GetMembers("DeepClone").IsEmpty && HasOtherDeepCloneable(type, cloneable)
            : type.FindImplementationForInterfaceMember(cloneable.GetMembers()[0]) is IMethodSymbol { ExplicitInterfaceImplementations.IsEmpty: false };
    }

    private static ITypeSymbol? FindClassConstraint(ITypeParameterSymbol typeParameter)
    {
        foreach (var type in typeParameter.ConstraintTypes)
        {
            if ((type is ITypeParameterSymbol nested ? FindClassConstraint(nested) : type.TypeKind == TypeKind.Class ? type : null) is { } constraint)
            {
                return constraint;
            }
        }

        return null;
    }

    private static bool HasOtherDeepCloneable(ITypeSymbol type, INamedTypeSymbol cloneable) =>
        GetInterfaces(type).Any(x => x.HasFullyQualifiedMetadataName(IDeepCloneableName) && !SymbolEqualityComparer.Default.Equals(x, cloneable));

    private static bool IsSourceValue(ITypeSymbol type, Compilation compilation) =>
        (GetValueType(type) is INamedTypeSymbol { TypeKind: TypeKind.Struct, SpecialType: SpecialType.None } value) &&
        (value.IsTupleType || SymbolEqualityComparer.Default.Equals(value.ContainingAssembly, compilation.Assembly));

    private static bool HoldsShared(CloneMember member, INamedTypeSymbol symbol, Compilation compilation, CloneTarget target, bool copiesFields)
    {
        var count = GetSharedCount(member.Type, compilation);
        foreach (var other in target.Members)
        {
            if ((count > 0) && other.HasAccessorLogic && (other.Associated is null) &&
                (GetCloneStrategy(other, symbol, compilation) is CloneStrategy.DeepClone or CloneStrategy.InvariantArray or CloneStrategy.Array or CloneStrategy.List) &&
                CloneMemberCollector.GetWrittenNames((IPropertySymbol)other.Symbol).Exists(x => member.Any(y => CloneMemberCollector.GetName(y) == x.Name)) &&
                !WritesToShared(other, symbol, compilation, target, copiesFields))
            {
                count--;
            }
        }

        return count > 0;
    }

    private static int GetSharedCount(ITypeSymbol type, Compilation compilation)
    {
        var count = 0;
        var visited = new HashSet<ISymbol>(SymbolEqualityComparer.Default);
        var types = new Stack<ITypeSymbol>();
        types.Push(type);
        while (types.Count > 0)
        {
            var current = (INamedTypeSymbol)GetValueType(types.Pop());
            if (!visited.Add(current) || (GetNestingDepth(current) > MaxNestingDepth))
            {
                continue;
            }

            var fields = current.IsTupleType ? current.TupleElements : current.GetMembers().OfType<IFieldSymbol>();
            foreach (var field in fields)
            {
                if (field.IsStatic)
                {
                    continue;
                }

                var strategy = GetCloneStrategy(field.Type, compilation);
                if (strategy is CloneStrategy.DeepClone or CloneStrategy.InvariantArray or CloneStrategy.Array or CloneStrategy.List)
                {
                    count++;
                }
                else if ((strategy == CloneStrategy.Direct) && IsSourceValue(field.Type, compilation))
                {
                    types.Push(field.Type);
                }
            }
        }

        return count;
    }

    private static bool SetsClones(CloneTarget target, INamedTypeSymbol symbol, Compilation compilation)
    {
        // ReSharper disable once LoopCanBeConvertedToQuery
        foreach (var member in target.Members)
        {
            if ((member is { HasAccessorLogic: true, Type.IsValueType: false }) &&
                (GetCloneStrategy(member, symbol, compilation) is CloneStrategy.DeepClone or CloneStrategy.InvariantArray or CloneStrategy.Array or CloneStrategy.List))
            {
                return true;
            }
        }

        return false;
    }

    private static ITypeSymbol GetValueType(ITypeSymbol type) =>
        type is INamedTypeSymbol { OriginalDefinition.SpecialType: SpecialType.System_Nullable_T } nullable ? nullable.TypeArguments[0] : type;

    private static bool WritesToShared(CloneMember member, INamedTypeSymbol symbol, Compilation compilation, CloneTarget target, bool copiesFields)
    {
        if (member.Symbol.OriginalDefinition is IPropertySymbol { IsPartialDefinition: true, PartialImplementationPart: null })
        {
            return false;
        }

        var names = CloneMemberCollector.GetWrittenNames((IPropertySymbol)member.Symbol);
        var isGuessed = copiesFields && (member.Associated is null);
        if (!isGuessed && names.TrueForAll(static x => x.IsReplaced))
        {
            return false;
        }

        var hasShared = false;
        var isDetached = false;
        foreach (var other in target.Members)
        {
            if ((other.Symbol is not IFieldSymbol) && (other.Associated is null))
            {
                continue;
            }

            if (!ReferenceEquals(other, member) && other.Any(IsChanged) && IsShared(other, symbol, compilation, copiesFields))
            {
                return true;
            }

            if (isGuessed)
            {
                hasShared = hasShared || IsShared(other, symbol, compilation, copiesFields);
                isDetached = isDetached || other.Any(IsWritten);
            }
        }

        return hasShared && !isDetached;

        bool IsChanged(ISymbol x) => names.Contains((CloneMemberCollector.GetName(x), false));

        bool IsWritten(ISymbol x) => names.Exists(y => y.Name == CloneMemberCollector.GetName(x));
    }

    private static bool MayChangeShared(CloneMember member, INamedTypeSymbol symbol, Compilation compilation, CloneTarget target) =>
        target.Members.Exists(x => !ReferenceEquals(x, member) && ((x.Symbol is IFieldSymbol) || (x.Associated is not null)) && IsShared(x, symbol, compilation, true)) &&
        CloneMemberCollector.OnlyCallsMethods((IPropertySymbol)member.Symbol);

    private static bool IsShared(CloneMember member, INamedTypeSymbol symbol, Compilation compilation, bool copiesFields) =>
        !member.Type.IsValueType && GetCloneStrategy(member, symbol, compilation) switch
        {
            CloneStrategy.Shallow or CloneStrategy.Unknown => true,
            CloneStrategy.Reference => copiesFields,
            _ => false
        };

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

    private static WriteStep GetWriteStep(CloneMember member, CloneStrategy strategy, CloneCreation creation, WriteAccess access, bool isFilled, bool isWrittenBeforeSetters)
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

        if (isWrittenBeforeSetters)
        {
            return WriteStep.Storage;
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
            CloneStrategy.Direct or CloneStrategy.DeepClone => type.IsUnmanagedType || (type.SpecialType == SpecialType.System_String),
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
        !type.ContainsType(x => (x.SpecialType == SpecialType.None) && MemberCollector.CanBeObsolete(x) && MemberCollector.IsObsoleteError(x, within));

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

        return member.IsRequired || ((strategy == CloneStrategy.DeepClone) && member.Type.IsValueType) ? CloneStrategy.Unknown : CloneStrategy.Reference;
    }

    private static bool IsIgnored(ISymbol symbol) =>
        MemberCollector.HasEffectiveAttribute(symbol, IgnoreCloneAttributeName);

    private static bool IsIgnoredOrShallow(ISymbol symbol) =>
        IsIgnored(symbol) || MemberCollector.HasEffectiveAttribute(symbol, ShallowCloneAttributeName);

    private static CloneStrategy GetCloneStrategy(ITypeSymbol typeSymbol, Compilation compilation)
    {
        if (typeSymbol.SpecialType == SpecialType.System_String)
        {
            return CloneStrategy.Direct;
        }

        if (typeSymbol.IsValueType)
        {
            return IsDeepCloneableValue(GetValueType(typeSymbol), compilation) ? CloneStrategy.DeepClone : CloneStrategy.Direct;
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

    private static bool IsDeepCloneableValue(ITypeSymbol type, Compilation compilation) =>
        (type.SpecialType == SpecialType.None) &&
        (type.TypeKind is TypeKind.Struct or TypeKind.TypeParameter) &&
        !SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, compilation.GetSpecialType(SpecialType.System_Object).ContainingAssembly) &&
        IsDeepCloneable(type, compilation);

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
            var current = GetValueType(types.Pop());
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
        GetInterfaces(type).Any(x => IsDeepCloneableAs(x, type, compilation));

    private static bool IsDeepCloneableAs(INamedTypeSymbol cloneable, ITypeSymbol type, Compilation compilation) =>
        cloneable.HasFullyQualifiedMetadataName(IDeepCloneableName) && compilation.ClassifyCommonConversion(cloneable.TypeArguments[0], type).IsImplicit;

    private static IEnumerable<INamedTypeSymbol> GetInterfaces(ITypeSymbol type) =>
        type switch
        {
            ITypeParameterSymbol typeParameter => typeParameter.ConstraintTypes.SelectMany(GetInterfaces),
            INamedTypeSymbol { TypeKind: TypeKind.Interface } named => named.AllInterfaces.Add(named),
            _ => type.AllInterfaces
        };

    private static ElementCopy GetElementCopy(INamedTypeSymbol symbol, CloneCreation creation, out INamedTypeSymbol? owner)
    {
        owner = null;
        if ((creation is not (CloneCreation.New or CloneCreation.MemberwiseClone)) || (symbol.BaseType is null or { SpecialType: SpecialType.System_Object }))
        {
            return ElementCopy.None;
        }

        var hidesItems = false;
        var type = symbol;
        while ((type is not null) && SymbolEqualityComparer.Default.Equals(type.ContainingAssembly, symbol.ContainingAssembly))
        {
            hidesItems = hidesItems || !type.GetMembers("Items").IsEmpty;
            type = type.BaseType;
        }

        if (type is null or { SpecialType: SpecialType.System_Object })
        {
            return ElementCopy.None;
        }

        var collection = default(INamedTypeSymbol);
        foreach (var x in type.AllInterfaces)
        {
            var isGeneric = x.OriginalDefinition.SpecialType == SpecialType.System_Collections_Generic_ICollection_T;
            if ((isGeneric || x.HasFullyQualifiedMetadataName("System.Collections.ICollection")) &&
                (type.FindImplementationForInterfaceMember(x.GetMembers("Count")[0]) is { IsAbstract: false }))
            {
                collection = x;
                if (isGeneric)
                {
                    break;
                }
            }
        }

        if (collection is null)
        {
            return ElementCopy.None;
        }

        owner = type;
        if ((creation == CloneCreation.MemberwiseClone) || !collection.IsGenericType)
        {
            return ElementCopy.None;
        }

        for (var current = type; current is not null; current = current.BaseType)
        {
            if (IsList(current))
            {
                owner = current;
                return ElementCopy.List;
            }

            if (CollectionTypes.IsReadOnlyCollection(current))
            {
                return ElementCopy.None;
            }
        }

        if (!hidesItems && (type.HasFullyQualifiedMetadataName("System.Collections.ObjectModel.Collection`1") || type.HasFullyQualifiedMetadataName("System.Collections.ObjectModel.ObservableCollection`1")))
        {
            return ElementCopy.Items;
        }

        owner = collection;
        return ElementCopy.Collection;
    }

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
        builder.Disable("CS0612, CS0618, CS8601, CS8607");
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

        if (type.ElementCopy == ElementCopy.List)
        {
            builder.Indent().Append("var elements = (").Append(type.ElementOwner).Append(")clone;").NewLine();
            builder.Indent().Append("elements.Clear();").NewLine();
        }
        else if (type.ElementCopy == ElementCopy.Collection)
        {
            BuildElements(builder, "var elements = (" + type.ElementOwner + ")this;", "var target = (" + type.ElementOwner + ")clone;");
        }

        foreach (var member in members.Where(static x => x.Step is WriteStep.Storage or WriteStep.Property or WriteStep.Setter))
        {
            BuildAssignment(builder, member, type);
        }

        foreach (var member in members.Where(static x => x.SetsBeforeFill))
        {
            builder.Indent()
                .Append("if ((").Append(GetFilledList(member, "this")).Append(" is null) || (").Append(GetFilledList(member, "clone")).Append(" is null))")
                .NewLine();
            builder.BeginScope();
            BuildFillSetter(builder, member.Accessor!);
            builder.EndScope();
        }

        foreach (var member in members.Where(static x => x.Step == WriteStep.Field))
        {
            BuildAssignment(builder, member, type);
        }

        foreach (var member in members.Where(static x => x.NeedsRestore || (x.Step == WriteStep.Restore)))
        {
            BuildAssignment(builder, member, type);
        }

        if (type.ElementCopy == ElementCopy.List)
        {
            if (type.HasSetterLogic)
            {
                builder.Indent().Append("elements.Clear();").NewLine();
            }

            builder.Indent().Append("elements.AddRange(this);").NewLine();
        }
        else if (type.ElementCopy == ElementCopy.Items)
        {
            BuildElements(builder, "var elements = this.Items;", "var target = clone.Items;");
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

    private static void BuildAssignment(SourceBuilder builder, MemberModel member, TypeModel type)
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
            var source = (type.IsValueType && member.Accessor.IsField, type.IsReadOnly) switch
            {
                (true, true) => "ref global::System.Runtime.CompilerServices.Unsafe.AsRef(in this)",
                (true, false) => "ref this",
                _ => GetReceiver(member)
            };
            BuildAccessorCall(builder, member, member.Accessor, type.IsValueType ? "ref clone" : "clone", source);
        }

        builder.Append(";").NewLine();
    }

    private static string GetReceiver(MemberModel member) =>
        member.IsReadFromBase ? "base" : "this";

    private static void BuildElements(SourceBuilder builder, string source, string target)
    {
        builder.Indent().Append(source).NewLine();
        builder.Indent().Append(target).NewLine();
        builder.Indent().Append("if ((elements != target) && !target.IsReadOnly)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("target.Clear();").NewLine();
        builder.Indent().Append("foreach (var element in elements)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("target.Add(element);").NewLine();
        builder.EndScope();
        builder.EndScope();
    }

    private static void BuildFill(SourceBuilder builder, MemberModel member, string suffix)
    {
        var source = "source" + suffix;
        var target = "target" + suffix;
        builder.Indent()
            .Append("if ((").Append(GetFilledList(member, "this")).Append(" is { } ").Append(source)
            .Append(") && (").Append(GetFilledList(member, "clone")).Append(" is { } ").Append(target)
            .Append(") && (").Append(source).Append(" != ").Append(target).Append("))")
            .NewLine();
        builder.BeginScope();
        builder.Indent().Append(target).Append(".Clear();").NewLine();
        builder.Indent().Append(target).Append(".AddRange(").Append(source).Append(");").NewLine();
        builder.EndScope();

        if ((member.Accessor is not null) && !member.SetsBeforeFill)
        {
            builder.Indent().Append("else").NewLine();
            builder.BeginScope();
            BuildFillSetter(builder, member.Accessor);
            builder.EndScope();
        }
    }

    private static string GetFilledList(MemberModel member, string target) =>
        member.IsNamed ? target + "." + CSharpIdentifier.Escape(member.Name) : GetAccessorExpression(member.Accessor!) + "(" + target + ")";

    private static void BuildFillSetter(SourceBuilder builder, AccessorModel accessor) =>
        builder.Indent().Append("__Clone").Append(accessor.Name).Append("(this, clone);").NewLine();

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
            case CloneStrategy.DeepCloneValue:
            case CloneStrategy.DeepCloneNullable:
                var operand = String.IsNullOrEmpty(member.TypeName) ? source : "((" + member.TypeName + ")" + source + ")";
                builder.Append(operand).AppendIf(member.Strategy == CloneStrategy.DeepCloneNullable, "?").Append(".DeepClone()");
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

    private enum ElementCopy
    {
        None,
        List,
        Items,
        Collection
    }

    private enum WriteStep
    {
        Initializer,
        Storage,
        Property,
        Setter,
        Field,
        Restore,
        Fill
    }

    private enum CloneStrategy
    {
        Ignore,
        Direct,
        DeepClone,
        DeepCloneValue,
        DeepCloneNullable,
        InvariantArray,
        Array,
        List,
        Shallow,
        Unknown,
        Reference
    }

    private sealed record CloneTarget(CloneCreation Creation, List<CloneMember> Members)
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
        AccessorModel? Accessor,
        bool CanBeRestored)
    {
        public bool NeedsRestore { get; init; }

        public bool SetsBeforeFill { get; init; }
    }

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
        bool IsReadOnly,
        CloneCreation Creation,
        ElementCopy ElementCopy,
        string ElementOwner,
        bool HasSetterLogic,
        string Modifier,
        EquatableArray<MemberModel> Members,
        EquatableArray<string> AccessorTypes,
        bool IsUnsafe,
        string HintName,
        string DisplayName,
        EquatableArray<UsingInfo> Usings) : IGeneratedType;
}
