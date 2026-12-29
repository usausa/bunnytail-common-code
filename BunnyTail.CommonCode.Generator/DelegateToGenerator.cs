namespace BunnyTail.CommonCode.Generator;

using System;
using System.Collections.Immutable;
using System.Linq;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using SourceGenerateHelper;

[Generator]
public sealed class DelegateToGenerator : IIncrementalGenerator
{
    private const string GenerateAttributeName = "BunnyTail.CommonCode.GenerateDelegateToAttribute";
    private const string DelegateToAttributeName = "BunnyTail.CommonCode.DelegateToAttribute";
    private const string GenerateToStringAttributeName = "BunnyTail.CommonCode.GenerateToStringAttribute";
    private const string GenerateEqualityAttributeName = "BunnyTail.CommonCode.GenerateEqualityAttribute";
    private const string ObsoleteAttributeName = "System.ObsoleteAttribute";
    private const string ExperimentalAttributeName = "System.Diagnostics.CodeAnalysis.ExperimentalAttribute";
    private const string UnscopedRefAttributeName = "System.Diagnostics.CodeAnalysis.UnscopedRefAttribute";

    private const string ReferenceParameterName = "__target";

    private static readonly string[] ContractAttributeNames =
    [
        ObsoleteAttributeName,
        "System.Diagnostics.CodeAnalysis.AllowNullAttribute",
        "System.Diagnostics.CodeAnalysis.DisallowNullAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullAttribute",
        "System.Diagnostics.CodeAnalysis.MaybeNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.NotNullIfNotNullAttribute",
        "System.Diagnostics.CodeAnalysis.DoesNotReturnAttribute",
        "System.Diagnostics.CodeAnalysis.DynamicallyAccessedMembersAttribute",
        ExperimentalAttributeName,
        "System.Diagnostics.CodeAnalysis.RequiresAssemblyFilesAttribute",
        "System.Diagnostics.CodeAnalysis.RequiresDynamicCodeAttribute",
        "System.Diagnostics.CodeAnalysis.RequiresUnreferencedCodeAttribute"
    ];

    private static readonly string[] CallerAttributeNames =
    [
        "System.Diagnostics.CodeAnalysis.ConstantExpectedAttribute",
        "System.Diagnostics.CodeAnalysis.DoesNotReturnIfAttribute",
        "System.Diagnostics.CodeAnalysis.MemberNotNullAttribute",
        "System.Diagnostics.CodeAnalysis.MemberNotNullWhenAttribute",
        "System.Diagnostics.CodeAnalysis.StringSyntaxAttribute",
        "System.Runtime.CompilerServices.CallerArgumentExpressionAttribute",
        "System.Runtime.CompilerServices.CallerFilePathAttribute",
        "System.Runtime.CompilerServices.CallerLineNumberAttribute",
        "System.Runtime.CompilerServices.CallerMemberNameAttribute",
        "System.Runtime.CompilerServices.InterpolatedStringHandlerArgumentAttribute",
        "System.Runtime.CompilerServices.OverloadResolutionPriorityAttribute",
        "System.Runtime.Versioning.ObsoletedOSPlatformAttribute",
        "System.Runtime.Versioning.RequiresPreviewFeaturesAttribute",
        "System.Runtime.Versioning.SupportedOSPlatformAttribute",
        "System.Runtime.Versioning.SupportedOSPlatformGuardAttribute",
        "System.Runtime.Versioning.UnsupportedOSPlatformAttribute",
        "System.Runtime.Versioning.UnsupportedOSPlatformGuardAttribute"
    ];

    private static readonly HashSet<string> ForwardedAttributeNames = new(
        ContractAttributeNames
            .Concat(CallerAttributeNames)
            .Append(UnscopedRefAttributeName)
            .Select(static x => x.Substring(x.LastIndexOf('.') + 1))
            .SelectMany(static x => new[] { x, x.Substring(0, x.Length - "Attribute".Length) }),
        StringComparer.Ordinal);

    private static readonly SymbolDisplayFormat ConstraintFormat =
        SymbolDisplayFormats.FullyQualifiedNullable.AddGenericsOptions(SymbolDisplayGenericsOptions.IncludeTypeConstraints);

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
            .SelectMany(static (x, _) => GeneratedTypes.SelectDiagnostics(x, "GenerateDelegateTo").Distinct()));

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
            return Results.Error<TypeModel>(new DiagnosticInfo(Diagnostics.DelegateToInvalidTypeDefinition, syntax.Identifier.GetLocation(), symbol.Name));
        }

        var ns = String.IsNullOrEmpty(symbol.ContainingNamespace.Name) ? string.Empty : symbol.ContainingNamespace.ToDisplayString();

        var containingTypes = symbol.GetContainingTypes()
            .Select(static x => new ContainingTypeModel(x.GetDeclarationName(), x.GetDeclarationKeyword()))
            .ToArray();

        var compilation = context.SemanticModel.Compilation;
        var members = new List<MemberModel>();
        var diagnostics = new List<DiagnosticInfo>();
        var usings = default(List<UsingInfo>?);
        var owners = new Dictionary<INamedTypeSymbol, ISymbol?>(SymbolEqualityComparer.Default);
        var generated = new List<(ISymbol Member, ISymbol Owner)>();
        var allowsUnsafe = PointerTypes.AllowsUnsafe(compilation);
        var hasDelegate = false;

        foreach (var candidate in symbol.GetMembers())
        {
            var (memberType, delegateAttr) = candidate switch
            {
                IFieldSymbol field => (field.Type, field.FindAttribute(DelegateToAttributeName)),
                IPropertySymbol property => (property.Type, property.FindAttribute(DelegateToAttributeName)),
                _ => (null, null)
            };
            if ((memberType is null) || (delegateAttr is null))
            {
                continue;
            }

            var member = (candidate as IFieldSymbol)?.AssociatedSymbol ?? candidate;

            hasDelegate = true;

            var memberInterfaces = GetInterfaces(memberType);
            var interfaces = memberInterfaces;
            if (delegateAttr.TryGetNamedArgument<INamedTypeSymbol>("InterfaceType", out var specifiedInterface))
            {
                if ((specifiedInterface.TypeKind != TypeKind.Interface) || !memberInterfaces.Contains(specifiedInterface, SymbolEqualityComparer.Default))
                {
                    diagnostics.Add(new DiagnosticInfo(
                        Diagnostics.DelegateToInvalidInterfaceType,
                        member.Locations.FirstOrDefault() ?? syntax.Identifier.GetLocation(),
                        member.Name,
                        specifiedInterface.ToDisplayString()));
                    continue;
                }

                interfaces = GetInterfaces(specifiedInterface);
            }
            else if (memberType is not (INamedTypeSymbol or ITypeParameterSymbol))
            {
                continue;
            }

            var target = (member.IsStatic ? GetTypeName(symbol) + "." : "this.") + CSharpIdentifier.Escape(member.Name) +
                         (memberType.NullableAnnotation == NullableAnnotation.Annotated ? "!" : string.Empty);
            var isUpdatable = !memberType.IsReferenceType && (member is IFieldSymbol { IsReadOnly: false });

            var shared = default(List<INamedTypeSymbol>?);
            foreach (var iface in interfaces.OrderByDescending(static x => x.AllInterfaces.Length))
            {
                if (owners.TryGetValue(iface, out var owner))
                {
                    if ((owner is not null) && !SymbolEqualityComparer.Default.Equals(owner, member))
                    {
                        shared ??= [];
                        shared.Add(iface);
                    }

                    continue;
                }

                var interfaceName = iface.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable);
                var implementsInterface = ContainsInterface(symbol.AllInterfaces, iface);
                var isInterfaceUnsafe = PointerTypes.NeedsUnsafe(iface, compilation);
                var isReceiverUnsafe = isInterfaceUnsafe || PointerTypes.NeedsUnsafe(memberType, compilation);
                var isDelegated = false;
                foreach (var interfaceMember in iface.GetMembers())
                {
                    if (!IsDelegatable(interfaceMember))
                    {
                        continue;
                    }

                    var declared = FindDeclaredMember(symbol, interfaceMember, compilation);
                    if ((declared is not null) && (!implementsInterface || !CanImplementExplicitly(symbol, declared) || !DeclaresInterface(symbol, iface)))
                    {
                        continue;
                    }

                    var explicitInterface = declared is null ? null : interfaceName;
                    var (conflict, conflictOwner) = FindSameSignature(generated, interfaceMember, compilation);
                    if (conflict is not null)
                    {
                        if (!implementsInterface ||
                            !DeclaresInterface(symbol, iface) ||
                            (SymbolEqualityComparer.Default.Equals(conflictOwner, member) &&
                             HasSameShape(conflict, interfaceMember, compilation) &&
                             HasSameImplementation(memberType, conflict, interfaceMember)))
                        {
                            isDelegated = true;
                            continue;
                        }

                        explicitInterface = interfaceName;
                    }

                    var receiver = target;
                    var reference = default(ReferenceCall?);
                    if (((explicitInterface is not null) && !CanCallDirectly(member, memberType, interfaceMember)) ||
                        NeedsInterfaceCast(memberType, memberInterfaces, interfaceMember, compilation))
                    {
                        if (!compilation.IsSymbolAccessibleWithin(iface, symbol))
                        {
                            continue;
                        }

                        if (isUpdatable)
                        {
                            receiver = ReferenceParameterName;
                            reference = new ReferenceCall(target, NeedsScope(interfaceMember) ? "scoped ref" : "ref", interfaceName + (memberType is { IsRefLikeType: true } or ITypeParameterSymbol { AllowsRefLikeType: true } ? ", allows ref struct" : string.Empty));
                        }
                        else
                        {
                            receiver = "((" + interfaceName + ")" + target + ")";
                        }
                    }

                    var isSignatureUnsafe = ((explicitInterface is not null) && isInterfaceUnsafe) || (allowsUnsafe && ContainsPointer(interfaceMember));
                    var isUnsafe = isSignatureUnsafe || isReceiverUnsafe;
                    var modifier = (explicitInterface is null ? "public " : string.Empty) + (isSignatureUnsafe ? "unsafe " : string.Empty);
                    var typeParameters = interfaceMember is IMethodSymbol { IsGenericMethod: true } genericMethod ? genericMethod.TypeParameters : [];
                    var lines = interfaceMember switch
                    {
                        IMethodSymbol method => RenderMethod(method, typeParameters, symbol, modifier, explicitInterface, receiver, reference, isUnsafe),
                        IPropertySymbol property => RenderProperty(property, symbol, modifier, explicitInterface, receiver, reference, implementsInterface, isUnsafe, compilation),
                        IEventSymbol @event => RenderEvent(@event, modifier, explicitInterface, receiver, reference, isUnsafe),
                        _ => null
                    };
                    if (lines is null)
                    {
                        continue;
                    }

                    members.Add(new MemberModel(new EquatableArray<string>(lines.ToArray())));
                    isDelegated = true;
                    if (explicitInterface is null)
                    {
                        generated.Add((interfaceMember, member));
                    }

                    if (GeneratedTypes.IsUndefined(iface) || ContainsUndefined(interfaceMember, typeParameters))
                    {
                        AddUsings(ref usings, compilation, symbol, memberType, memberInterfaces, iface);
                    }
                }

                owners.Add(iface, isDelegated ? member : null);
            }

            if (shared is not null)
            {
                diagnostics.AddRange(CreateSharedInterfaceDiagnostics(symbol, member, shared, member.Locations.FirstOrDefault() ?? syntax.Identifier.GetLocation()));
            }
        }

        if (!hasDelegate)
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.DelegateToNoDelegateField, syntax.Identifier.GetLocation(), symbol.Name));
        }

        if (members.Count == 0)
        {
            return new Result<TypeModel>(default!, new EquatableArray<DiagnosticInfo>(diagnostics));
        }

        var className = symbol.GetDeclarationName();
        return new Result<TypeModel>(
            new TypeModel(
                ns,
                new EquatableArray<ContainingTypeModel>(containingTypes),
                className,
                symbol.GetDeclarationKeyword(),
                new EquatableArray<MemberModel>(members),
                HintNameBuilder.BuildFromType(symbol, "DelegateTo"),
                symbol.ToDisplayString(),
                usings is null ? default : new EquatableArray<UsingInfo>(usings)),
            new EquatableArray<DiagnosticInfo>(diagnostics));
    }

    private static string GetTypeName(INamedTypeSymbol type)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            foreach (var parameter in current.TypeParameters)
            {
                if (HasTypeParameter(current.ContainingType, parameter.Name))
                {
                    return type.GetDeclarationName();
                }
            }
        }

        return type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable);
    }

    private static Dictionary<ISymbol, string>? GetTypeParameterNames(IMethodSymbol method, ImmutableArray<ITypeParameterSymbol> typeParameters, INamedTypeSymbol type)
    {
        var names = default(Dictionary<ISymbol, string>?);
        foreach (var parameter in typeParameters)
        {
            if (HasTypeParameter(type, parameter.Name))
            {
                names ??= new Dictionary<ISymbol, string>(SymbolEqualityComparer.Default);
                names.Add(parameter, GetUnusedName(parameter.Name, method, typeParameters, type, names));
            }
        }

        return names;
    }

    private static string GetUnusedName(string baseName, IMethodSymbol method, ImmutableArray<ITypeParameterSymbol> typeParameters, INamedTypeSymbol type, Dictionary<ISymbol, string> names)
    {
        var index = 1;
        while (IsUsed(baseName + index))
        {
            index++;
        }

        return baseName + index;

        bool IsUsed(string name) =>
            (name == method.Name) ||
            HasTypeParameter(type, name) ||
            names.ContainsValue(name) ||
            typeParameters.Any(x => x.Name == name) ||
            method.Parameters.Any(x => x.Name == name);
    }

    private static bool HasTypeParameter(INamedTypeSymbol? type, string name)
    {
        for (var current = type; current is not null; current = current.ContainingType)
        {
            foreach (var argument in current.TypeArguments)
            {
                if (argument.Name == name)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static ImmutableArray<INamedTypeSymbol> GetInterfaces(ITypeSymbol type) =>
        type switch
        {
            INamedTypeSymbol { TypeKind: TypeKind.Interface } named => named.AllInterfaces.Insert(0, named),
            ITypeParameterSymbol typeParameter =>
                [.. typeParameter.ConstraintTypes.SelectMany(static x => GetInterfaces(x))],
            _ => type.AllInterfaces
        };

    private static IEnumerable<DiagnosticInfo> CreateSharedInterfaceDiagnostics(INamedTypeSymbol type, ISymbol member, List<INamedTypeSymbol> interfaces, Location location) =>
        interfaces
            .Where(x => !interfaces.Any(y => y.AllInterfaces.Contains(x, SymbolEqualityComparer.Default)))
            .Select(x => new DiagnosticInfo(Diagnostics.DelegateToSharedInterface, location, type.Name, x.ToDisplayString(), member.Name));

    private static bool IsDelegatable(ISymbol member) =>
        !member.IsStatic &&
        (member.DeclaredAccessibility == Accessibility.Public) &&
        (member.IsAbstract || member.IsVirtual) &&
        (member is IMethodSymbol { MethodKind: MethodKind.Ordinary } or IPropertySymbol or IEventSymbol);

    private static ISymbol? FindDeclaredMember(INamedTypeSymbol type, ISymbol interfaceMember, Compilation compilation)
    {
        var implementation = type.FindImplementationForInterfaceMember(interfaceMember);
        if ((implementation is not null) && (implementation.ContainingType.TypeKind != TypeKind.Interface))
        {
            return implementation;
        }

        for (var current = type; current is not null; current = current.BaseType)
        {
            var isBase = !SymbolEqualityComparer.Default.Equals(current, type);
            foreach (var candidate in current.GetMembers(interfaceMember.Name))
            {
                if ((!isBase || (candidate.DeclaredAccessibility != Accessibility.Private)) &&
                    HasSameSignature(candidate, interfaceMember, compilation))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static bool CanImplementExplicitly(INamedTypeSymbol type, ISymbol declared) =>
        declared.IsStatic ||
        ((declared.ContainingType.SpecialType is SpecialType.System_Object or SpecialType.System_ValueType) &&
         !IsGenerated(type, declared.Name == nameof(ToString) ? GenerateToStringAttributeName : GenerateEqualityAttributeName));

    private static bool IsGenerated(INamedTypeSymbol type, string attributeName)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.HasAttribute(attributeName))
            {
                return true;
            }
        }

        return false;
    }

    private static (ISymbol? Member, ISymbol? Owner) FindSameSignature(List<(ISymbol Member, ISymbol Owner)> generated, ISymbol interfaceMember, Compilation compilation)
    {
        foreach (var entry in generated)
        {
            if (HasSameSignature(entry.Member, interfaceMember, compilation))
            {
                return entry;
            }
        }

        return default;
    }

    private static bool HasSameSignature(ISymbol x, ISymbol y, Compilation compilation)
    {
        if (x.Name != y.Name)
        {
            return false;
        }

        return (x, y) switch
        {
            (IMethodSymbol xm, IMethodSymbol ym) => (xm.Arity == ym.Arity) && HasSameParameters(xm.Parameters, ConstructLike(ym, xm).Parameters, compilation),
            (IPropertySymbol { IsIndexer: true } xp, IPropertySymbol { IsIndexer: true } yp) => HasSameParameters(xp.Parameters, yp.Parameters, compilation),
            _ => true
        };
    }

    private static bool HasSameShape(ISymbol x, ISymbol y, Compilation compilation) =>
        (x, y) switch
        {
            (IMethodSymbol xm, IMethodSymbol ym) =>
                (xm.RefKind == ym.RefKind) && IsIdentity(xm.ReturnType, ConstructLike(ym, xm).ReturnType, compilation),
            (IPropertySymbol xp, IPropertySymbol yp) =>
                (xp.RefKind == yp.RefKind) && IsIdentity(xp.Type, yp.Type, compilation) && HasAccessorsOf(xp, yp),
            (IEventSymbol xe, IEventSymbol ye) => IsIdentity(xe.Type, ye.Type, compilation),
            _ => false
        };

    private static bool HasSameImplementation(ITypeSymbol type, ISymbol x, ISymbol y) =>
        (type.FindImplementationForInterfaceMember(x) is { } implementation) &&
        SymbolEqualityComparer.Default.Equals(implementation, type.FindImplementationForInterfaceMember(y));

    private static bool HasAccessorsOf(IPropertySymbol property, IPropertySymbol other)
    {
        if ((other.GetMethod is not null) && (property.GetMethod is null))
        {
            return false;
        }

        return (other.SetMethod is null) ||
               ((property.SetMethod is not null) && (property.SetMethod.IsInitOnly == other.SetMethod.IsInitOnly));
    }

    private static IMethodSymbol ConstructLike(IMethodSymbol method, IMethodSymbol other) =>
        (method.Arity > 0) && (method.Arity == other.Arity) ? method.Construct([.. other.TypeParameters]) : method;

    private static bool HasSameParameters(ImmutableArray<IParameterSymbol> x, ImmutableArray<IParameterSymbol> y, Compilation compilation)
    {
        if (x.Length != y.Length)
        {
            return false;
        }

        for (var i = 0; i < x.Length; i++)
        {
            if (((x[i].RefKind == RefKind.None) != (y[i].RefKind == RefKind.None)) || !IsIdentity(x[i].Type, y[i].Type, compilation))
            {
                return false;
            }
        }

        return true;
    }

    private static bool IsIdentity(ITypeSymbol x, ITypeSymbol y, Compilation compilation)
    {
        if (SymbolEqualityComparer.Default.Equals(x, y))
        {
            return true;
        }

        if ((x is INamedTypeSymbol) && (y is INamedTypeSymbol) && !SymbolEqualityComparer.Default.Equals(x.OriginalDefinition, y.OriginalDefinition))
        {
            return false;
        }

        return compilation.ClassifyCommonConversion(x, y).IsIdentity;
    }

    private static bool DeclaresInterface(INamedTypeSymbol type, INamedTypeSymbol interfaceType) =>
        (type.BaseType is not { } baseType) ||
        !ContainsInterface(baseType.AllInterfaces, interfaceType) ||
        type.Interfaces.Any(x => SymbolEqualityComparer.Default.Equals(x, interfaceType) || ContainsInterface(x.AllInterfaces, interfaceType));

    private static bool CanCallDirectly(ISymbol member, ITypeSymbol memberType, ISymbol interfaceMember) =>
        !memberType.IsReferenceType &&
        ((member is IFieldSymbol { IsReadOnly: false }) || (interfaceMember is IMethodSymbol or IPropertySymbol { SetMethod: null }));

    private static bool NeedsScope(ISymbol interfaceMember) =>
        interfaceMember switch
        {
            IMethodSymbol method => (method.ReturnsByRef || method.ReturnsByRefReadonly || method.ReturnType.IsRefLikeType || method.Parameters.Any(static x => x.Type.IsRefLikeType)) &&
                                    !method.HasAttribute(UnscopedRefAttributeName),
            IPropertySymbol property => (property.ReturnsByRef || property.ReturnsByRefReadonly || property.Type.IsRefLikeType || property.Parameters.Any(static x => x.Type.IsRefLikeType)) &&
                                        !property.HasAttribute(UnscopedRefAttributeName) &&
                                        (property.GetMethod?.HasAttribute(UnscopedRefAttributeName) != true),
            _ => false
        };

    private static bool NeedsInterfaceCast(ITypeSymbol memberType, ImmutableArray<INamedTypeSymbol> memberInterfaces, ISymbol interfaceMember, Compilation compilation)
    {
        if (memberType.TypeKind is TypeKind.Interface or TypeKind.TypeParameter)
        {
            return IsAmbiguous(memberInterfaces, interfaceMember, compilation) ||
                   ((memberType is ITypeParameterSymbol typeParameter) && NeedsInterfaceCast(typeParameter, interfaceMember, compilation));
        }

        var implementation = memberType.FindImplementationForInterfaceMember(interfaceMember);
        if ((implementation is not null) && (IsHidden(memberType, implementation, compilation) || (memberType.IsReferenceType && RejectsCallers(implementation, interfaceMember))))
        {
            return true;
        }

        return implementation switch
        {
            IMethodSymbol method => (method.MethodKind == MethodKind.ExplicitInterfaceImplementation) || (method.ContainingType.TypeKind == TypeKind.Interface),
            IPropertySymbol property => !property.ExplicitInterfaceImplementations.IsEmpty || (property.ContainingType.TypeKind == TypeKind.Interface),
            IEventSymbol @event => !@event.ExplicitInterfaceImplementations.IsEmpty || (@event.ContainingType.TypeKind == TypeKind.Interface),
            _ => true
        };
    }

    private static bool NeedsInterfaceCast(ITypeParameterSymbol typeParameter, ISymbol interfaceMember, Compilation compilation)
    {
        foreach (var constraintType in typeParameter.ConstraintTypes)
        {
            var needsCast = constraintType switch
            {
                ITypeParameterSymbol nested => NeedsInterfaceCast(nested, interfaceMember, compilation),
                { TypeKind: TypeKind.Interface } => false,
                _ when ContainsInterface(constraintType.AllInterfaces, interfaceMember.ContainingType) =>
                    NeedsInterfaceCast(constraintType, constraintType.AllInterfaces, interfaceMember, compilation),
                _ => HasMember(constraintType, interfaceMember.Name)
            };
            if (needsCast)
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasMember(ITypeSymbol type, string name)
    {
        for (var current = type; (current is not null) && (current.SpecialType != SpecialType.System_Object); current = current.BaseType)
        {
            if (!current.GetMembers(name).IsEmpty)
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsHidden(ITypeSymbol type, ISymbol implementation, Compilation compilation)
    {
        var declaringType = GetFirstDeclaration(implementation).ContainingType;
        for (var current = type; (current is not null) && !SymbolEqualityComparer.Default.Equals(current, declaringType); current = current.BaseType)
        {
            foreach (var candidate in current.GetMembers(implementation.Name))
            {
                if (!candidate.IsOverride && MayAcceptArguments(candidate, implementation, compilation))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool MayAcceptArguments(ISymbol candidate, ISymbol member, Compilation compilation) =>
        (candidate, member) switch
        {
            (IMethodSymbol x, IMethodSymbol y) => ((y.Arity == 0) || (x.Arity == y.Arity)) && MayAcceptArguments(x.Parameters, y.Parameters, compilation),
            (IPropertySymbol { IsIndexer: true } x, IPropertySymbol { IsIndexer: true } y) => MayAcceptArguments(x.Parameters, y.Parameters, compilation),
            _ => true
        };

    private static bool MayAcceptArguments(ImmutableArray<IParameterSymbol> candidates, ImmutableArray<IParameterSymbol> parameters, Compilation compilation)
    {
        if ((candidates.Length > 0) && candidates[candidates.Length - 1].IsParams)
        {
            return parameters.Length >= candidates.Length - 1;
        }

        if (candidates.Length < parameters.Length)
        {
            return false;
        }

        for (var i = 0; i < candidates.Length; i++)
        {
            if (i >= parameters.Length)
            {
                return candidates[i].IsOptional;
            }

            var type = candidates[i].Type;
            if ((type is not ITypeParameterSymbol { TypeParameterKind: TypeParameterKind.Method }) &&
                (type is not INamedTypeSymbol { IsGenericType: true }) &&
                !compilation.ClassifyCommonConversion(parameters[i].Type, type).Exists)
            {
                return false;
            }
        }

        return true;
    }

    private static bool RejectsCallers(ISymbol implementation, ISymbol interfaceMember)
    {
        var member = GetFirstDeclaration(implementation);
        var declaration = GetDeclaration<MemberDeclarationSyntax>(member);
        if (MayHaveForwardedAttribute(declaration?.AttributeLists) && HasRejectingAttribute(member, interfaceMember))
        {
            return true;
        }

        return (member is IPropertySymbol property) &&
               (interfaceMember is IPropertySymbol interfaceProperty) &&
               MayHaveForwardedAccessorAttribute(declaration as BasePropertyDeclarationSyntax) &&
               (((interfaceProperty.GetMethod is { } getter) && HasRejectingAttribute(property.GetMethod, getter)) ||
                ((interfaceProperty.SetMethod is { } setter) && HasRejectingAttribute(property.SetMethod, setter)));
    }

    private static ISymbol GetFirstDeclaration(ISymbol member)
    {
        while (member.IsOverride)
        {
            var overridden = member switch
            {
                IMethodSymbol method => method.OverriddenMethod,
                IPropertySymbol property => property.OverriddenProperty,
                IEventSymbol @event => @event.OverriddenEvent,
                _ => default(ISymbol)
            };
            if (overridden is null)
            {
                break;
            }

            member = overridden;
        }

        return member;
    }

    private static bool HasRejectingAttribute(ISymbol? member, ISymbol interfaceMember)
    {
        foreach (var attribute in member?.GetAttributes() ?? [])
        {
            if ((attribute.AttributeClass is { } attributeClass) &&
                ((IsReportedObsolete(attribute, attributeClass) && !interfaceMember.HasAttribute(ObsoleteAttributeName)) ||
                 (attributeClass.HasFullyQualifiedMetadataName(ExperimentalAttributeName) && !interfaceMember.HasAttribute(ExperimentalAttributeName))))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsReportedObsolete(AttributeData attribute, INamedTypeSymbol attributeClass) =>
        attributeClass.HasFullyQualifiedMetadataName(ObsoleteAttributeName) &&
        (attribute.ConstructorArguments.Any(static x => x.Value is true) || attribute.NamedArguments.Any(static x => x.Key == "DiagnosticId"));

    private static bool IsAmbiguous(ImmutableArray<INamedTypeSymbol> interfaces, ISymbol interfaceMember, Compilation compilation)
    {
        var containingType = interfaceMember.ContainingType;
        foreach (var iface in interfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(iface, containingType))
            {
                continue;
            }

            if (iface.OriginalDefinition.GetMembers(interfaceMember.Name).IsEmpty || ContainsInterface(containingType.AllInterfaces, iface))
            {
                continue;
            }

            var isDerived = ContainsInterface(iface.AllInterfaces, containingType);
            foreach (var candidate in iface.GetMembers(interfaceMember.Name))
            {
                if (isDerived ? MayAcceptArguments(candidate, interfaceMember, compilation) : HasSameSignature(candidate, interfaceMember, compilation))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool ContainsInterface(ImmutableArray<INamedTypeSymbol> interfaces, INamedTypeSymbol interfaceType)
    {
        foreach (var iface in interfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(iface, interfaceType))
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsPointer(ISymbol interfaceMember) =>
        interfaceMember switch
        {
            IMethodSymbol method => PointerTypes.ContainsPointer(method.ReturnType) ||
                                    method.Parameters.Any(static x => PointerTypes.ContainsPointer(x.Type)) ||
                                    method.TypeParameters.Any(static x => x.ConstraintTypes.Any(PointerTypes.ContainsPointer)),
            IPropertySymbol property => PointerTypes.ContainsPointer(property.Type) || property.Parameters.Any(static x => PointerTypes.ContainsPointer(x.Type)),
            IEventSymbol @event => PointerTypes.ContainsPointer(@event.Type),
            _ => false
        };

    private static void AddUsings(ref List<UsingInfo>? usings, Compilation compilation, INamedTypeSymbol symbol, ITypeSymbol memberType, ImmutableArray<INamedTypeSymbol> memberInterfaces, INamedTypeSymbol iface)
    {
        GeneratedTypes.AddUsings(ref usings, compilation, symbol);
        for (var type = memberType; type is not null; type = type.BaseType)
        {
            GeneratedTypes.AddUsings(ref usings, compilation, type);
        }

        foreach (var type in memberInterfaces)
        {
            if (SymbolEqualityComparer.Default.Equals(type, iface) || ContainsInterface(type.AllInterfaces, iface))
            {
                GeneratedTypes.AddUsings(ref usings, compilation, type);
            }
        }
    }

    private static bool ContainsUndefined(ISymbol interfaceMember, ImmutableArray<ITypeParameterSymbol> typeParameters) =>
        interfaceMember switch
        {
            IMethodSymbol method => GeneratedTypes.IsUndefined(method.ReturnType) ||
                                    method.Parameters.Any(static x => GeneratedTypes.IsUndefined(x.Type)) ||
                                    typeParameters.Any(static x => x.ConstraintTypes.Any(GeneratedTypes.IsUndefined)),
            IPropertySymbol property => GeneratedTypes.IsUndefined(property.Type) || (property.IsIndexer && property.Parameters.Any(static x => GeneratedTypes.IsUndefined(x.Type))),
            IEventSymbol @event => GeneratedTypes.IsUndefined(@event.Type),
            _ => false
        };

    // ------------------------------------------------------------
    // Member
    // ------------------------------------------------------------

    private static List<string> RenderMethod(IMethodSymbol method, ImmutableArray<ITypeParameterSymbol> typeParameters, INamedTypeSymbol type, string modifier, string? explicitInterface, string receiver, ReferenceCall? reference, bool isUnsafe)
    {
        var lines = new List<string>();
        var isPublic = explicitInterface is null;
        var declaration = GetDeclaration<MethodDeclarationSyntax>(method);
        if (MayHaveForwardedAttribute(declaration?.AttributeLists))
        {
            AddAttributes(lines, method.GetAttributes(), isPublic, type.IsValueType);
        }

        var returnAttribute = lines.Count;
        if (MayHaveAttribute(declaration?.AttributeLists))
        {
            AddAttributes(lines, method.GetReturnTypeAttributes(), false, false, "return: ");
        }

        var names = GetTypeParameterNames(method, typeParameters, type);
        var returnType = RenderRefKind(method.RefKind) + RenderType(method.ReturnType, names);
        var header = new StringBuilder(modifier)
            .Append(returnType)
            .Append(' ');
        if (explicitInterface is not null)
        {
            header.Append(explicitInterface).Append('.');
        }

        header.Append(CSharpIdentifier.Escape(method.Name));
        var typeParameterList = AppendTypeParameters(header, typeParameters, names, declaration?.TypeParameterList);
        header.Append('(');
        AppendParameters(header, method.Parameters, names, isPublic, declaration?.ParameterList);
        header.Append(')');
        lines.Add(header.ToString());

        var constraints = isPublic ? RenderConstraints(method, typeParameters, names) : RenderExplicitConstraints(typeParameters, names);
        if (constraints.Length > 0)
        {
            lines.Add("   " + constraints);
        }

        var arguments = String.Join(", ", method.Parameters.Select(RenderArgument));
        var call = receiver + "." + CSharpIdentifier.Escape(method.Name) + typeParameterList + "(" + arguments + ")";
        var result = method.ReturnsVoid ? string.Empty : method.RefKind == RefKind.None ? "return " : "return ref ";
        var statement = result + call + ";";
        if (reference is not null)
        {
            statement = RenderReferenceCall(reference, String.Concat(lines.Skip(returnAttribute).TakeWhile(static x => x.StartsWith("[return: ", StringComparison.Ordinal)).Select(static x => x + " ")) + "static " + returnType, result, arguments, RenderParameters(method.Parameters, names, declaration?.ParameterList), statement);
        }

        lines.Add("{");
        lines.Add("    " + (isUnsafe ? "unsafe { " + statement + " }" : statement));
        lines.Add("}");
        return lines;
    }

    private static string RenderReferenceCall(ReferenceCall reference, string declaration, string result, string arguments, string parameters, string statement) =>
        result + "__Call(ref " + reference.Target + (arguments.Length > 0 ? ", " : string.Empty) + arguments + "); " +
        declaration + " __Call<__T>(" + reference.Modifier + " __T " + ReferenceParameterName + (parameters.Length > 0 ? ", " : string.Empty) + parameters + ") where __T : " + reference.Constraint + " { " + statement + " }";

    private static string RenderParameters(ImmutableArray<IParameterSymbol> parameters, Dictionary<ISymbol, string>? names, BaseParameterListSyntax? list)
    {
        var buffer = new StringBuilder();
        AppendParameters(buffer, parameters, names, false, list);
        return buffer.ToString();
    }

    private static List<string>? RenderProperty(IPropertySymbol property, INamedTypeSymbol type, string modifier, string? explicitInterface, string receiver, ReferenceCall? reference, bool implementsInterface, bool isUnsafe, Compilation compilation)
    {
        var getMethod = GetCallableAccessor(property.GetMethod, type, compilation);
        var setMethod = GetCallableAccessor(property.SetMethod, type, compilation);
        var initOnly = setMethod is { IsInitOnly: true };
        if ((implementsInterface && (initOnly || IsRequired(property.GetMethod, getMethod) || IsRequired(property.SetMethod, setMethod))) ||
            ((getMethod is null) && ((setMethod is null) || initOnly)))
        {
            return null;
        }

        var lines = new List<string>();
        var isPublic = explicitInterface is null;
        var declaration = GetDeclaration<BasePropertyDeclarationSyntax>(property);
        if (MayHaveAttribute(declaration?.AttributeLists))
        {
            AddAttributes(lines, property.GetAttributes(), isPublic, type.IsValueType);
        }

        var definition = property.OriginalDefinition;
        var isMetadata = (declaration is null) && definition.DeclaringSyntaxReferences.IsEmpty;
        var allowsNull = !definition.Type.IsValueType || (definition.Type.OriginalDefinition.SpecialType == SpecialType.System_Nullable_T);
        if (isMetadata && allowsNull)
        {
            AddNullAttributes(lines, definition.GetMethod);
            AddNullAttributes(lines, definition.SetMethod);
        }

        var propertyType = property.Type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable);
        var header = new StringBuilder(modifier)
            .Append(RenderRefKind(property.RefKind))
            .Append(propertyType)
            .Append(' ');
        if (explicitInterface is not null)
        {
            header.Append(explicitInterface).Append('.');
        }

        string access;
        var arguments = string.Empty;
        var parameterList = (declaration as IndexerDeclarationSyntax)?.ParameterList;
        if (property.IsIndexer)
        {
            header.Append("this[");
            AppendParameters(header, property.Parameters, null, isPublic, parameterList);
            header.Append(']');
            arguments = String.Join(", ", property.Parameters.Select(RenderArgument));
            access = receiver + "[" + arguments + "]";
        }
        else
        {
            header.Append(CSharpIdentifier.Escape(property.Name));
            access = receiver + "." + CSharpIdentifier.Escape(property.Name);
        }

        lines.Add(header.ToString());
        lines.Add("{");
        var mayHaveAccessorAttribute = MayHaveForwardedAccessorAttribute(declaration);
        var mayHaveValueAttribute = allowsNull && mayHaveAccessorAttribute && MayHaveValueAttribute(declaration);
        if (getMethod is not null)
        {
            var result = property.RefKind == RefKind.None ? "return " : "return ref ";
            lines.Add(reference is null
                ? RenderAccessor(RenderAccessorAttributes(definition.GetMethod!) + "get", "return ", (property.RefKind == RefKind.None ? string.Empty : "ref ") + access, isUnsafe)
                : RenderAccessor(RenderAccessorAttributes(definition.GetMethod!) + "get", RenderReferenceCall(reference, "static " + RenderRefKind(property.RefKind) + propertyType, result, arguments, RenderParameters(property.Parameters, null, parameterList), result + access + ";"), isUnsafe));
        }

        if ((setMethod is not null) && !initOnly)
        {
            lines.Add(reference is null
                ? RenderAccessor(RenderAccessorAttributes(definition.SetMethod!) + "set", string.Empty, access + " = value", isUnsafe)
                : RenderAccessor(RenderAccessorAttributes(definition.SetMethod!) + "set", RenderReferenceSetter(reference, arguments, RenderParameters(property.Parameters, null, parameterList), propertyType, access + " = value;"), isUnsafe));
        }

        lines.Add("}");
        return lines;

        string RenderAccessorAttributes(IMethodSymbol accessor)
        {
            var text = string.Empty;
            if (mayHaveAccessorAttribute)
            {
                foreach (var attribute in accessor.GetAttributes())
                {
                    if ((RenderAttribute(attribute, isPublic, type.IsValueType) is { } line) && !lines.Contains(line))
                    {
                        text += line + " ";
                    }
                }

                foreach (var attribute in mayHaveValueAttribute ? GetValueAttributes(accessor) : [])
                {
                    if ((!isMetadata || !IsNullAttribute(attribute)) &&
                        (RenderAttribute(attribute, false, false, accessor.MethodKind == MethodKind.PropertyGet ? "return: " : "param: ") is { } line))
                    {
                        text += line + " ";
                    }
                }
            }

            return text;
        }
    }

    private static IMethodSymbol? GetCallableAccessor(IMethodSymbol? accessor, INamedTypeSymbol type, Compilation compilation) =>
        accessor?.DeclaredAccessibility switch
        {
            Accessibility.Public => accessor,
            Accessibility.Internal or Accessibility.ProtectedOrInternal => compilation.IsSymbolAccessibleWithin(accessor, type) ? accessor : null,
            _ => null
        };

    private static bool IsRequired(IMethodSymbol? accessor, IMethodSymbol? called) =>
        (called is null) && (accessor is { IsAbstract: true });

    private static string RenderReferenceSetter(ReferenceCall reference, string arguments, string parameters, string type, string statement) =>
        RenderReferenceCall(
            reference,
            "static void",
            string.Empty,
            arguments + (arguments.Length > 0 ? ", " : string.Empty) + "value",
            parameters + (parameters.Length > 0 ? ", " : string.Empty) + type + " value",
            statement);

    private static List<string> RenderEvent(IEventSymbol @event, string modifier, string? explicitInterface, string receiver, ReferenceCall? reference, bool isUnsafe)
    {
        var lines = new List<string>(5);
        if (MayHaveForwardedAttribute(GetDeclaration<MemberDeclarationSyntax>(@event)?.AttributeLists))
        {
            AddAttributes(lines, @event.GetAttributes(), explicitInterface is null, false);
        }

        var eventType = @event.Type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable);
        var header = new StringBuilder(modifier)
            .Append("event ")
            .Append(eventType)
            .Append(' ');
        if (explicitInterface is not null)
        {
            header.Append(explicitInterface).Append('.');
        }

        header.Append(CSharpIdentifier.Escape(@event.Name));

        var access = receiver + "." + CSharpIdentifier.Escape(@event.Name);
        lines.Add(header.ToString());
        lines.Add("{");
        lines.Add(RenderEventAccessor("add", " += value"));
        lines.Add(RenderEventAccessor("remove", " -= value"));
        lines.Add("}");
        return lines;

        string RenderEventAccessor(string keyword, string operation) =>
            reference is null
                ? RenderAccessor(keyword, string.Empty, access + operation, isUnsafe)
                : RenderAccessor(keyword, RenderReferenceSetter(reference, string.Empty, string.Empty, eventType, access + operation + ";"), isUnsafe);
    }

    private static string RenderAccessor(string keyword, string statement, string expression, bool isUnsafe) =>
        "    " + keyword + (isUnsafe ? " { unsafe { " + statement + expression + "; } }" : " => " + expression + ";");

    private static string RenderAccessor(string keyword, string statements, bool isUnsafe) =>
        "    " + keyword + (isUnsafe ? " { unsafe { " + statements + " } }" : " { " + statements + " }");

    private static string RenderRefKind(RefKind refKind) =>
        refKind switch
        {
            RefKind.Ref => "ref ",
            RefKind.RefReadOnly => "ref readonly ",
            _ => string.Empty
        };

    private static string RenderConstraints(IMethodSymbol method, ImmutableArray<ITypeParameterSymbol> typeParameters, Dictionary<ISymbol, string>? names) =>
        names is null
            ? typeParameters.GetConstraintClauses()
            : RenderParts(method.ToDisplayParts(ConstraintFormat).SkipWhile(static x => x.ToString() != ">").Skip(1), names);

    private static string RenderExplicitConstraints(ImmutableArray<ITypeParameterSymbol> typeParameters, Dictionary<ISymbol, string>? names) =>
        String.Concat(typeParameters
            .Where(static x => !x.IsValueType)
            .Select(x => " where " + GetTypeParameterName(x, names) + (x.IsReferenceType ? " : class" : " : default")));

    private static string RenderType(ITypeSymbol type, Dictionary<ISymbol, string>? names) =>
        names is null
            ? type.ToDisplayString(SymbolDisplayFormats.FullyQualifiedNullable)
            : RenderParts(type.ToDisplayParts(SymbolDisplayFormats.FullyQualifiedNullable), names);

    private static string RenderParts(IEnumerable<SymbolDisplayPart> parts, Dictionary<ISymbol, string> names) =>
        String.Concat(parts.Select(x => (x.Symbol is not null) && names.TryGetValue(x.Symbol, out var name) ? name : x.ToString()));

    private static string AppendTypeParameters(StringBuilder buffer, ImmutableArray<ITypeParameterSymbol> typeParameters, Dictionary<ISymbol, string>? names, TypeParameterListSyntax? list)
    {
        if (typeParameters.IsEmpty)
        {
            return string.Empty;
        }

        var start = buffer.Length;
        var hasAttribute = false;
        foreach (var parameter in typeParameters)
        {
            buffer.Append(parameter.Ordinal == 0 ? "<" : ", ");
            if (MayHaveAttribute(list?.Parameters[parameter.Ordinal].AttributeLists))
            {
                var length = buffer.Length;
                AppendAttributes(buffer, parameter.GetAttributes(), false, false);
                hasAttribute = hasAttribute || (buffer.Length > length);
            }

            buffer.Append(GetTypeParameterName(parameter, names));
        }

        buffer.Append('>');
        return hasAttribute
            ? RenderTypeParameters(typeParameters, names)
            : buffer.ToString(start, buffer.Length - start);
    }

    private static string RenderTypeParameters(ImmutableArray<ITypeParameterSymbol> typeParameters, Dictionary<ISymbol, string>? names)
    {
        var list = "<";
        for (var i = 0; i < typeParameters.Length; i++)
        {
            list += GetTypeParameterName(typeParameters[i], names) + (i < typeParameters.Length - 1 ? ", " : ">");
        }

        return list;
    }

    private static string GetTypeParameterName(ITypeParameterSymbol parameter, Dictionary<ISymbol, string>? names) =>
        (names is not null) && names.TryGetValue(parameter, out var name) ? name : CSharpIdentifier.Escape(parameter.Name);

    private static void AppendParameters(StringBuilder buffer, ImmutableArray<IParameterSymbol> parameters, Dictionary<ISymbol, string>? names, bool isPublic, BaseParameterListSyntax? list)
    {
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i > 0)
            {
                buffer.Append(", ");
            }

            AppendParameter(buffer, parameters[i], names, isPublic, list?.Parameters[i].AttributeLists);
        }
    }

    private static void AppendParameter(StringBuilder buffer, IParameterSymbol parameter, Dictionary<ISymbol, string>? names, bool isPublic, SyntaxList<AttributeListSyntax>? attributeLists)
    {
        if (MayHaveAttribute(attributeLists))
        {
            AppendAttributes(buffer, parameter.GetAttributes(), isPublic, true);
        }

        if (parameter.IsParams)
        {
            buffer.Append("params ");
        }

        if ((parameter.ScopedKind != ScopedKind.None) && (parameter.RefKind != RefKind.Out))
        {
            buffer.Append("scoped ");
        }

        buffer.Append(parameter.RefKind switch
        {
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            RefKind.In => "in ",
            RefKind.RefReadOnlyParameter => "ref readonly ",
            _ => string.Empty
        });
        buffer
            .Append(RenderType(parameter.Type, names))
            .Append(' ')
            .Append(CSharpIdentifier.Escape(parameter.Name));

        if (isPublic && parameter.HasExplicitDefaultValue)
        {
            buffer.Append(" = ").Append(RenderDefaultValue(parameter, names));
        }
    }

    private static string RenderDefaultValue(IParameterSymbol parameter, Dictionary<ISymbol, string>? names)
    {
        if (GeneratedTypes.IsUndefined(parameter.Type))
        {
            var syntax = GeneratedTypes.IsUndefined(parameter.OriginalDefinition.Type)
                ? parameter.DeclaringSyntaxReferences.FirstOrDefault()?.GetSyntax() as ParameterSyntax
                : null;
            return syntax?.Default?.Value.ToString() ?? "default!";
        }

        if ((names is null) || (RenderType(parameter.Type, names) == RenderType(parameter.Type, null)))
        {
            return parameter.GetDefaultValueExpression() ?? "default";
        }

        return parameter.ExplicitDefaultValue is { } value
            ? "(" + RenderType(parameter.Type.GetUnderlyingType(), names) + ")(" + CSharpLiteral.FormatUntyped(value) + ")"
            : "default!";
    }

    private static string RenderArgument(IParameterSymbol parameter) =>
        parameter.RefKind switch
        {
            RefKind.Ref => "ref ",
            RefKind.Out => "out ",
            RefKind.In or RefKind.RefReadOnlyParameter => "in ",
            _ => string.Empty
        } + CSharpIdentifier.Escape(parameter.Name);

    private static T? GetDeclaration<T>(ISymbol member)
        where T : MemberDeclarationSyntax
    {
        var references = member.DeclaringSyntaxReferences;
        var node = references.Length == 1 ? references[0].GetSyntax() : null;
        return ((node is VariableDeclaratorSyntax ? node.Parent?.Parent : node) is T syntax) && !syntax.Modifiers.Any(SyntaxKind.PartialKeyword) ? syntax : null;
    }

    private static bool MayHaveAttribute(SyntaxList<AttributeListSyntax>? lists) =>
        lists is not { Count: 0 };

    private static bool MayHaveForwardedAttribute(SyntaxList<AttributeListSyntax>? lists)
    {
        if (lists is null)
        {
            return true;
        }

        foreach (var list in lists.Value)
        {
            foreach (var attribute in list.Attributes)
            {
                if (ForwardedAttributeNames.Contains(attribute.Name.GetLastToken().ValueText))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool MayHaveForwardedAccessorAttribute(BasePropertyDeclarationSyntax? declaration)
    {
        if (declaration is null)
        {
            return true;
        }

        if (declaration.AccessorList is { } list)
        {
            foreach (var accessor in list.Accessors)
            {
                if (MayHaveForwardedAttribute(accessor.AttributeLists))
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static bool MayHaveValueAttribute(BasePropertyDeclarationSyntax? declaration) =>
        (declaration?.AccessorList is not { } list) ||
        list.Accessors.Any(static x => x.AttributeLists.Any(static y => y.Target is not null));

    private static void AddAttributes(List<string> lines, ImmutableArray<AttributeData> attributes, bool isPublic, bool allowsUnscopedRef, string target = "")
    {
        foreach (var attribute in attributes)
        {
            if (RenderAttribute(attribute, isPublic, allowsUnscopedRef, target) is { } line)
            {
                lines.Add(line);
            }
        }
    }

    private static void AppendAttributes(StringBuilder buffer, ImmutableArray<AttributeData> attributes, bool isPublic, bool allowsUnscopedRef)
    {
        foreach (var attribute in attributes)
        {
            if (RenderAttribute(attribute, isPublic, allowsUnscopedRef) is { } text)
            {
                buffer.Append(text).Append(' ');
            }
        }
    }

    private static void AddNullAttributes(List<string> lines, IMethodSymbol? accessor)
    {
        if (accessor is null)
        {
            return;
        }

        foreach (var attribute in GetValueAttributes(accessor))
        {
            if (IsNullAttribute(attribute) && (RenderAttribute(attribute, false, false) is { } line))
            {
                lines.Add(line);
            }
        }
    }

    private static ImmutableArray<AttributeData> GetValueAttributes(IMethodSymbol accessor)
    {
        if (accessor.MethodKind == MethodKind.PropertyGet)
        {
            return accessor.GetReturnTypeAttributes();
        }

        var parameters = accessor.Parameters;
        return parameters[parameters.Length - 1].GetAttributes();
    }

    private static bool IsNullAttribute(AttributeData attribute) =>
        attribute.AttributeClass?.Name is "AllowNullAttribute" or "DisallowNullAttribute" or "MaybeNullAttribute" or "NotNullAttribute";

    private static string? RenderAttribute(AttributeData attribute, bool isPublic, bool allowsUnscopedRef, string target = "")
    {
        if ((attribute.AttributeClass is not { } attributeClass) || (GetForwardedName(attributeClass, isPublic, allowsUnscopedRef) is not { } name))
        {
            return null;
        }

        var text = "[" + target + "global::" + name;
        if (attribute.ConstructorArguments.IsEmpty && attribute.NamedArguments.IsEmpty)
        {
            return text + "]";
        }

        var arguments = attribute.ConstructorArguments
            .SelectMany(static x => (x.Kind == TypedConstantKind.Array) && !x.IsNull ? x.Values : [x])
            .Select(static x => x.ToCSharpExpression())
            .Concat(attribute.NamedArguments.Select(static x => x.Value.ToCSharpExpression() is { } value ? x.Key + " = " + value : null))
            .ToList();
        return arguments.Contains(null) ? null : text + "(" + String.Join(", ", arguments) + ")]";
    }

    private static string? GetForwardedName(INamedTypeSymbol attributeClass, bool isPublic, bool allowsUnscopedRef)
    {
        if (!ForwardedAttributeNames.Contains(attributeClass.Name))
        {
            return null;
        }

        if (allowsUnscopedRef && attributeClass.HasFullyQualifiedMetadataName(UnscopedRefAttributeName))
        {
            return UnscopedRefAttributeName;
        }

        return ContractAttributeNames.FirstOrDefault(attributeClass.HasFullyQualifiedMetadataName) ??
               (isPublic ? CallerAttributeNames.FirstOrDefault(attributeClass.HasFullyQualifiedMetadataName) : null);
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

        builder.AutoGenerated();
        builder.EnableNullable();
        builder.Disable("CS0108, CS0612, CS0618, CS8763, CS8774, CS8776");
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

        var first = true;
        foreach (var member in type.Members)
        {
            if (!first)
            {
                builder.NewLine();
            }
            first = false;

            foreach (var line in member.Lines)
            {
                builder.Indent().Append(line).NewLine();
            }
        }

        builder.EndScope();

        for (var i = 0; i < containingTypes.Count; i++)
        {
            builder.EndScope();
        }
    }

    // ------------------------------------------------------------
    // Model
    // ------------------------------------------------------------

    private sealed record ReferenceCall(
        string Target,
        string Modifier,
        string Constraint);

    private sealed record ContainingTypeModel(
        string ClassName,
        string Keyword);

    private sealed record MemberModel(
        EquatableArray<string> Lines);

    private sealed record TypeModel(
        string Namespace,
        EquatableArray<ContainingTypeModel> ContainingTypes,
        string ClassName,
        string Keyword,
        EquatableArray<MemberModel> Members,
        string HintName,
        string DisplayName,
        EquatableArray<UsingInfo> Usings) : IGeneratedType;
}
