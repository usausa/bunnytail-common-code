namespace BunnyTail.CommonCode.Generator;

using System;
using System.Collections.Immutable;
using System.Globalization;
using System.Linq;
using System.Text;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;

using SourceGenerateHelper;

[Generator]
public sealed class ToStringGenerator : IIncrementalGenerator
{
    private const string GenerateAttributeName = "BunnyTail.CommonCode.GenerateToStringAttribute";
    private const string IgnoreAttributeName = "BunnyTail.CommonCode.IgnoreToStringAttribute";
    private const string FormatAttributeName = "BunnyTail.CommonCode.ToStringFormatAttribute";

    private const string OptionPrefix = "CommonCodeGeneratorToString";

    private const string EncodedOptionPrefix = "_CommonCodeGeneratorToString";

    private const string EllipsisLiteral = "...";

    private const char MaskKeepChar = '#';

    private const string TypeNameCacheField = "__ToStringPrefix";
    private const string TypeNameFormatMethod = "__FormatTypeName";

    private static readonly string[] PrimitiveTypeNames =
    [
        "bool",
        "byte",
        "sbyte",
        "char",
        "decimal",
        "double",
        "float",
        "int",
        "uint",
        "long",
        "ulong",
        "short",
        "ushort",
        "object",
        "string"
    ];

    // ------------------------------------------------------------
    // Initialize
    // ------------------------------------------------------------

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var optionProvider = context.AnalyzerConfigOptionsProvider
            .Select(static (provider, _) => GetOptions(provider));

        context.ReportDiagnostics(optionProvider.SelectMany(static (option, _) => option.Diagnostics));

        var allowUnsafeProvider = context.CompilationProvider
            .Select(static (compilation, _) => PointerTypes.AllowsUnsafe(compilation));
        var generateOptionProvider = optionProvider
            .Combine(allowUnsafeProvider)
            .Select(static (x, _) => x.Left.Value with { SkipLocalsInit = x.Left.Value.SkipLocalsInit && x.Right });

        var targetProvider = context.SyntaxProvider
            .ForAttributeWithMetadataName(
                GenerateAttributeName,
                static (node, _) => IsTypeSyntax(node),
                static (context, _) => GetTypeModel(context))
            .Collect();

        context.ReportDiagnostics(targetProvider
            .Combine(optionProvider)
            .SelectMany(static (input, _) => SelectDiagnostics(input.Left, input.Right.Value)));

        var models = targetProvider
            .SelectMany(static (x, _) => GeneratedTypes.SelectTypes(x).Select(static y => y.Type))
            .WithTrackingName("Models")
            .Combine(generateOptionProvider);
        context.RegisterSourceOutput(
            models,
            static (spc, pair) => Execute(spc, pair.Right, pair.Left));
    }

    private static bool IsTypeSyntax(SyntaxNode node) =>
        node is TypeDeclarationSyntax and not InterfaceDeclarationSyntax;

    private static IEnumerable<DiagnosticInfo> SelectDiagnostics(ImmutableArray<Result<TargetModel>> results, OptionModel options) =>
        GeneratedTypes.SelectDiagnostics(results, "GenerateToString")
            .Concat(options.Members == MemberKindOption.PropertyAndField ? results.SelectValue().SelectMany(static x => x.FieldDiagnostics) : [])
            .Distinct();

    // ------------------------------------------------------------
    // Option
    // ------------------------------------------------------------

    private static Result<OptionModel> GetOptions(AnalyzerConfigOptionsProvider provider)
    {
        var options = provider.GlobalOptions;
        var diagnostics = new List<DiagnosticInfo>();

        var typeName = GetEnumOption(options, "TypeName", TypeNameOption.Simple, diagnostics);
        var typeArgument = GetEnumOption(options, "TypeArgument", TypeArgumentOption.Include, diagnostics);
        var nullMode = GetEnumOption(options, "Null", NullOption.Literal, diagnostics);
        var nullLiteral = GetStringOption(options, "NullLiteral", "null");
        var collection = GetEnumOption(options, "Collection", CollectionOption.Expand, diagnostics);
        var collectionLimit = GetIntOption(options, "CollectionLimit", -1, diagnostics);
        var members = GetEnumOption(options, "Members", MemberKindOption.Property, diagnostics);
        var innerSpace = GetEnumOption(options, "InnerSpace", SpaceOption.Space, diagnostics);
        var typeNameSpace = GetEnumOption(options, "TypeNameSpace", SpaceOption.Space, diagnostics);
        var separator = GetStringOption(options, "Separator", ", ");
        var assign = GetStringOption(options, "Assign", " = ");
        var collectionInnerSpace = GetEnumOption(options, "CollectionInnerSpace", SpaceOption.None, diagnostics);
        var collectionSeparator = GetStringOption(options, "CollectionSeparator", ", ");

        var bracket = GetEnumOption(options, "Bracket", BracketOption.Brace, diagnostics);
        var openBracket = ResolveBracket(bracket, GetStringOption(options, "OpenBracket", string.Empty), true);
        var closeBracket = ResolveBracket(bracket, GetStringOption(options, "CloseBracket", string.Empty), false);
        var hasBracket = (openBracket.Length > 0) || (closeBracket.Length > 0);

        var collectionBracket = GetEnumOption(options, "CollectionBracket", BracketOption.Square, diagnostics);
        var collectionOpenBracket = ResolveBracket(collectionBracket, GetStringOption(options, "CollectionOpenBracket", string.Empty), true);
        var collectionCloseBracket = ResolveBracket(collectionBracket, GetStringOption(options, "CollectionCloseBracket", string.Empty), false);
        var hasCollectionBracket = (collectionOpenBracket.Length > 0) || (collectionCloseBracket.Length > 0);

        var skipLocalsInit = GetBoolOption(options, "SkipLocalsInit", true, diagnostics);

        var model = new OptionModel(
            typeName,
            typeArgument,
            nullMode,
            nullLiteral,
            collection,
            collectionLimit,
            members,
            openBracket,
            closeBracket,
            hasBracket ? ResolveSpace(innerSpace) : string.Empty,
            typeName != TypeNameOption.None ? ResolveSpace(typeNameSpace) : string.Empty,
            separator,
            assign,
            collectionOpenBracket,
            collectionCloseBracket,
            hasCollectionBracket ? ResolveSpace(collectionInnerSpace) : string.Empty,
            collectionSeparator,
            skipLocalsInit);
        return new Result<OptionModel>(model, new EquatableArray<DiagnosticInfo>(diagnostics));
    }

    private static string ResolveBracket(BracketOption bracket, string value, bool open)
    {
        if (value.Length > 0)
        {
            return value;
        }

        return bracket switch
        {
            BracketOption.Brace => open ? "{" : "}",
            BracketOption.Parenthesis => open ? "(" : ")",
            BracketOption.Square => open ? "[" : "]",
            BracketOption.Angle => open ? "<" : ">",
            _ => string.Empty
        };
    }

    private static string ResolveSpace(SpaceOption space) =>
        space == SpaceOption.Space ? " " : string.Empty;

    private static T GetEnumOption<T>(AnalyzerConfigOptions options, string name, T defaultValue, List<DiagnosticInfo> diagnostics)
        where T : struct, Enum
    {
        var value = options.GetBuildProperty<string?>(OptionPrefix + name);
        if (String.IsNullOrEmpty(value))
        {
            return defaultValue;
        }

        if (Enum.TryParse<T>(value, true, out var result) && Enum.IsDefined(typeof(T), result))
        {
            return result;
        }

        AddInvalidValue(diagnostics, name, value!);
        return defaultValue;
    }

    private static string GetStringOption(AnalyzerConfigOptions options, string name, string defaultValue)
    {
        var value = Unquote(Trim(options.GetBase64BuildProperty(EncodedOptionPrefix + name) ?? string.Empty));
        return value.Length > 0 ? value : defaultValue;
    }

    private static bool GetBoolOption(AnalyzerConfigOptions options, string name, bool defaultValue, List<DiagnosticInfo> diagnostics)
    {
        var value = options.GetBuildProperty<string?>(OptionPrefix + name);
        if (String.IsNullOrEmpty(value))
        {
            return defaultValue;
        }

        if (Boolean.TryParse(value, out var result))
        {
            return result;
        }

        AddInvalidValue(diagnostics, name, value!);
        return defaultValue;
    }

    private static int GetIntOption(AnalyzerConfigOptions options, string name, int defaultValue, List<DiagnosticInfo> diagnostics)
    {
        var value = options.GetBuildProperty<string?>(OptionPrefix + name);
        if (String.IsNullOrEmpty(value))
        {
            return defaultValue;
        }

        if (Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
        {
            return result != 0 ? result : defaultValue;
        }

        AddInvalidValue(diagnostics, name, value!);
        return defaultValue;
    }

    private static void AddInvalidValue(List<DiagnosticInfo> diagnostics, string name, string value) =>
        diagnostics.Add(new DiagnosticInfo(Diagnostics.InvalidPropertyValue, null, OptionPrefix + name, value));

    private static string Trim(string value)
    {
        var start = 0;
        var end = value.Length;
        while ((start < end) && IsSpace(value[start]))
        {
            start++;
        }

        while ((start < end) && IsSpace(value[end - 1]))
        {
            end--;
        }

        return value.Substring(start, end - start);
    }

    private static bool IsSpace(char value) =>
        Char.IsWhiteSpace(value) && (value is not ('\r' or '\n' or '\u0085' or '\u2028' or '\u2029'));

    private static string Unquote(string value) =>
        (value.Length >= 2) && (value[0] == '"') && (value[value.Length - 1] == '"')
            ? value.Substring(1, value.Length - 2)
            : value;

    // ------------------------------------------------------------
    // Model
    // ------------------------------------------------------------

    private static Result<TargetModel> GetTypeModel(GeneratorAttributeSyntaxContext context)
    {
        var syntax = (TypeDeclarationSyntax)context.TargetNode;
        var symbol = (INamedTypeSymbol)context.TargetSymbol;

        if (!context.CanAddPartialDeclaration())
        {
            return Results.Error<TargetModel>(new DiagnosticInfo(Diagnostics.InvalidTypeDefinition, syntax.Identifier.GetLocation(), symbol.Name));
        }

        if (FindSealedToString(symbol) is { } sealedType)
        {
            return Results.Error<TargetModel>(new DiagnosticInfo(Diagnostics.ToStringSealed, syntax.Identifier.GetLocation(), symbol.Name, sealedType.Name));
        }

        var ns = String.IsNullOrEmpty(symbol.ContainingNamespace.Name) ? string.Empty : symbol.ContainingNamespace.ToDisplayString();

        var containingTypes = symbol.GetContainingTypes()
            .Select(static x => new ContainingTypeModel(x.GetDeclarationName(), x.GetDeclarationKeyword()))
            .ToArray();

        var diagnostics = new List<DiagnosticInfo>();
        var fieldDiagnostics = new List<DiagnosticInfo>();
        var members = CollectMembers(symbol, context.SemanticModel.Compilation, syntax.Identifier.GetLocation(), diagnostics, fieldDiagnostics);

        var className = symbol.GetDeclarationName();
        return new Result<TargetModel>(
            new TargetModel(
                new TypeModel(
                    ns,
                    new EquatableArray<ContainingTypeModel>(containingTypes),
                    className,
                    symbol.GetDeclarationKeyword(),
                    symbol.Name,
                    MakeFullName(symbol, ns),
                    new EquatableArray<string>(symbol.TypeParameters.Select(static x => x.Name)),
                    new EquatableArray<MemberModel>(members),
                    HintNameBuilder.BuildFromType(symbol),
                    symbol.ToDisplayString()),
                new EquatableArray<DiagnosticInfo>(fieldDiagnostics)),
            new EquatableArray<DiagnosticInfo>(diagnostics));
    }

    private static INamedTypeSymbol? FindSealedToString(INamedTypeSymbol symbol)
    {
        for (var current = symbol.BaseType; current is not null; current = current.BaseType)
        {
            foreach (var member in current.GetMembers("ToString"))
            {
                if (member is IMethodSymbol { IsOverride: true, Parameters.Length: 0 } method)
                {
                    return method.IsSealed ? current : null;
                }
            }
        }

        return null;
    }

    private static List<MemberModel> CollectMembers(INamedTypeSymbol symbol, Compilation compilation, Location typeLocation, List<DiagnosticInfo> diagnostics, List<DiagnosticInfo> fieldDiagnostics)
    {
        // Base type members are output first, same as record
        var result = new List<MemberModel>();
        foreach (var member in MemberCollector.GetInstanceMembers(symbol))
        {
            if (HasIgnore(member))
            {
                ReportFormatOnIgnored(diagnostics, member);
                continue;
            }

            if (member.DeclaredAccessibility != Accessibility.Public)
            {
                continue;
            }

            if (member is IPropertySymbol property)
            {
                if (!MemberCollector.IsReadable(property, symbol, compilation))
                {
                    continue;
                }

                result.Add(GetMemberModel(property, property.Type, false, compilation, typeLocation, diagnostics, diagnostics));
            }
            else if (member is IFieldSymbol field)
            {
                result.Add(GetMemberModel(field, field.Type, true, compilation, typeLocation, diagnostics, fieldDiagnostics));
            }
        }

        return result;
    }

    private static bool HasIgnore(ISymbol symbol) =>
        MemberCollector.HasEffectiveAttribute(symbol, IgnoreAttributeName);

    private static AttributeData? GetFormatAttribute(ISymbol symbol) =>
        MemberCollector.FindEffectiveAttribute(symbol, FormatAttributeName);

    private static Location? GetSourceLocation(ISymbol symbol) =>
        symbol.Locations.FirstOrDefault(static x => x.IsInSource);

    private static void ReportFormatOnIgnored(List<DiagnosticInfo> diagnostics, ISymbol symbol)
    {
        if (!symbol.HasAttribute(FormatAttributeName))
        {
            return;
        }

        var location = GetSourceLocation(symbol);
        if (location is not null)
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.ToStringFormatOnIgnored, location, symbol.Name));
        }
    }

    private static MemberModel GetMemberModel(ISymbol symbol, ITypeSymbol type, bool isField, Compilation compilation, Location typeLocation, List<DiagnosticInfo> diagnostics, List<DiagnosticInfo> typeDiagnostics)
    {
        var (hasElements, isNullAssignable, elementType) = GetMemberType(type);
        var isElementNullAssignable = (elementType is not null) && elementType.CanBeNull();
        var isElementUndefined = elementType is { TypeKind: TypeKind.Error };

        var format = default(string?);
        var maskPattern = default(string?);
        var maskChar = '\0';
        var maxLength = 0;

        var attr = GetFormatAttribute(symbol);
        if (attr is not null)
        {
            attr.TryGetConstructorArgument(0, out format);
            attr.TryGetNamedArgument("MaxLength", out maxLength);
            attr.TryGetNamedArgument("MaskChar", out maskChar);
            attr.TryGetNamedArgument("MaskPattern", out maskPattern);

            var location = GetSourceLocation(GetFormatDeclaration(symbol));
            if (location is not null)
            {
                if ((maskChar != '\0') && !String.IsNullOrEmpty(maskPattern))
                {
                    diagnostics.Add(new DiagnosticInfo(Diagnostics.ToStringMaskConflict, location, symbol.Name));
                }
                else if (String.IsNullOrEmpty(format) && (maxLength <= 0) && (maskChar == '\0') && String.IsNullOrEmpty(maskPattern))
                {
                    diagnostics.Add(new DiagnosticInfo(Diagnostics.ToStringFormatNoEffect, location, symbol.Name));
                }
            }
        }

        var isWritable = IsFixedMask(maskPattern) || (type.CanBeRefStruct() ? IsCharSpan(type) : !PointerTypes.IsPointer(type));
        if (!isWritable)
        {
            typeDiagnostics.Add(new DiagnosticInfo(Diagnostics.ToStringMemberNotWritable, GetSourceLocation(symbol) ?? typeLocation, symbol.Name, type.ToDisplayString()));
        }

        var isFormattable = String.IsNullOrEmpty(format) || HasFormattableConversion(type, compilation);
        if (!isFormattable && !CanBeExtended(type, compilation))
        {
            format = null;
            if (isWritable && !hasElements)
            {
                ReportFormatOfDeclaredType(diagnostics, GetFormatDeclaration(symbol).OriginalDefinition, compilation);
            }
        }

        return new MemberModel(
            symbol.Name,
            isField,
            hasElements,
            hasElements ? CollectionTypes.GetAssignedCondition(type) : null,
            isNullAssignable,
            isElementNullAssignable,
            type.TypeKind == TypeKind.Error,
            isElementUndefined,
            (elementType ?? type).TypeKind == TypeKind.Dynamic,
            format,
            isFormattable,
            maxLength,
            maskChar,
            maskPattern,
            isWritable,
            PointerTypes.NeedsUnsafe(type, compilation));
    }

    private static ISymbol GetFormatDeclaration(ISymbol symbol)
    {
        while (!symbol.HasAttribute(FormatAttributeName) && (symbol is IPropertySymbol { OverriddenProperty: { } overridden }))
        {
            symbol = overridden;
        }

        return symbol;
    }

    private static bool IsFixedMask(string? maskPattern) =>
        !String.IsNullOrEmpty(maskPattern) && (ParseMask(maskPattern!) is { Head: 0, Tail: 0 });

    private static bool IsCharSpan(ITypeSymbol type) =>
        (type is INamedTypeSymbol { TypeArguments.Length: 1 } named) &&
        (named.TypeArguments[0].SpecialType == SpecialType.System_Char) &&
        (type.HasFullyQualifiedMetadataName("System.Span`1") || type.HasFullyQualifiedMetadataName("System.ReadOnlySpan`1"));

    private static bool HasFormattableConversion(ITypeSymbol type, Compilation compilation) =>
        (compilation.GetTypeByMetadataName("System.IFormattable") is not { } formattable) ||
        compilation.ClassifyCommonConversion(type.GetUnderlyingType(), formattable).Exists;

    private static bool CanBeExtended(ITypeSymbol type, Compilation compilation)
    {
        for (var current = type.GetUnderlyingType(); current is not null; current = current.BaseType)
        {
            if ((current.TypeKind == TypeKind.Error) ||
                (SymbolEqualityComparer.Default.Equals(current.ContainingAssembly, compilation.Assembly) &&
                 current.DeclaringSyntaxReferences.Any(static x => (x.GetSyntax() is TypeDeclarationSyntax syntax) && syntax.Modifiers.Any(SyntaxKind.PartialKeyword))))
            {
                return true;
            }
        }

        return false;
    }

    private static void ReportFormatOfDeclaredType(List<DiagnosticInfo> diagnostics, ISymbol symbol, Compilation compilation)
    {
        var type = symbol is IPropertySymbol property ? property.Type : ((IFieldSymbol)symbol).Type;
        if (HasFormattableConversion(type, compilation))
        {
            return;
        }

        var location = GetSourceLocation(symbol);
        if (location is not null)
        {
            diagnostics.Add(new DiagnosticInfo(Diagnostics.ToStringFormatNotSupported, location, symbol.Name, type.ToDisplayString()));
        }
    }

    private static (bool HasElements, bool IsNullAssignable, ITypeSymbol? ElementType) GetMemberType(ITypeSymbol typeSymbol)
    {
        var isNullAssignable = typeSymbol.CanBeNull();

        if (!typeSymbol.SpecialType.Equals(SpecialType.System_String))
        {
            if (typeSymbol is IArrayTypeSymbol arrayTypeSymbol)
            {
                return (!PointerTypes.IsPointer(arrayTypeSymbol.ElementType), isNullAssignable, arrayTypeSymbol.ElementType);
            }

            var enumerable = CollectionTypes.FindEnumerable(typeSymbol, CollectionTypes.GetInterfaces(typeSymbol), out var isAmbiguous);
            if ((isAmbiguous ? GetEnumeratedType(typeSymbol) : enumerable?.TypeArguments[0]) is { } elementType)
            {
                return (!elementType.CanBeRefStruct(), isNullAssignable, elementType);
            }
        }

        return (false, isNullAssignable, null);
    }

    private static ITypeSymbol? GetEnumeratedType(ITypeSymbol typeSymbol)
    {
        for (var type = typeSymbol; type is not null; type = type.BaseType)
        {
            var method = type.GetMembers("GetEnumerator").OfType<IMethodSymbol>().FirstOrDefault(static x => (x.DeclaredAccessibility == Accessibility.Public) && !x.IsStatic && x.Parameters.IsEmpty);
            if (method is not null)
            {
                return method.ReturnType.GetMembers("Current").OfType<IPropertySymbol>().FirstOrDefault()?.Type;
            }
        }

        return null;
    }

    // ------------------------------------------------------------
    // Generator
    // ------------------------------------------------------------

    private static void Execute(SourceProductionContext context, OptionModel options, TypeModel type)
    {
        context.CancellationToken.ThrowIfCancellationRequested();

        using var builder = new SourceBuilder();
        BuildSource(builder, options, type);

        context.AddSource(type.HintName, builder);
    }

    private static void BuildSource(SourceBuilder builder, OptionModel options, TypeModel type)
    {
        var containingTypes = type.ContainingTypes;

        builder.AutoGenerated();
        builder.EnableNullable();
        builder.Disable("CS0612, CS0618");
        builder.NewLine();

        // Namespace
        if (!String.IsNullOrEmpty(type.Namespace))
        {
            builder.Namespace(type.Namespace);
            builder.NewLine();
        }

        // Containing types
        foreach (var containingType in containingTypes)
        {
            builder
                .Indent()
                .Append("partial ")
                .Append(containingType.Keyword)
                .Append(" ")
                .Append(containingType.ClassName)
                .NewLine();
            builder.BeginScope();
        }

        // Class
        builder
            .Indent()
            .Append("partial ")
            .Append(type.Keyword)
            .Append(" ")
            .Append(type.ClassName)
            .NewLine();
        builder.BeginScope();

        // Method
        BuildMember(builder, options, type);

        builder.EndScope();

        // End containing types
        for (var i = 0; i < containingTypes.Count; i++)
        {
            builder.EndScope();
        }
    }

    private static void BuildMember(SourceBuilder builder, OptionModel options, TypeModel type)
    {
        var members = new List<MemberModel>();
        // ReSharper disable once LoopCanBeConvertedToQuery
        foreach (var member in type.Members)
        {
            if ((member.IsField && (options.Members != MemberKindOption.PropertyAndField)) || !member.IsWritable)
            {
                continue;
            }

            members.Add(member);
        }

        var typeName = options.TypeName switch
        {
            TypeNameOption.Simple => type.SimpleName,
            TypeNameOption.Full => type.FullName,
            _ => string.Empty
        };
        var useTypeArgument = (options.TypeArgument == TypeArgumentOption.Include) &&
                              (options.TypeName != TypeNameOption.None) &&
                              (type.TypeParameters.Count > 0);

        var head = new StringBuilder();
        head.Append(options.TypeNameSpace).Append(options.OpenBracket).Append(options.InnerSpace);
        if (members.Count == 0)
        {
            head.Append(options.CloseBracket);
        }
        else
        {
            head.Append(members[0].Name).Append(options.Assign);
        }

        if (useTypeArgument)
        {
            BuildTypeNameCache(builder, type, typeName, head.ToString());
            builder.NewLine();
        }

        if (options.SkipLocalsInit && (members.Count > 0))
        {
            builder.Indent().Append("[global::System.Runtime.CompilerServices.SkipLocalsInit]").NewLine();
        }

        builder
            .Indent()
            .Append("public override string ToString()")
            .NewLine();

        var isUnsafe = members.Any(static x => x.IsUnsafe);
        PointerTypes.BeginBody(builder, isUnsafe);

        if (members.Count == 0)
        {
            builder.Indent().Append("return ");
            if (useTypeArgument)
            {
                builder.Append(TypeNameCacheField).Append(";").NewLine();
            }
            else
            {
                builder.Append("\"").Append(EscapeString(typeName + head)).Append("\";").NewLine();
            }

            builder.EndScope();
            return;
        }

        builder
            .Indent()
            .Append("global::System.Runtime.CompilerServices.RuntimeHelpers.EnsureSufficientExecutionStack();")
            .NewLine();
        builder
            .Indent()
            .Append("var handler = new global::System.Runtime.CompilerServices.DefaultInterpolatedStringHandler(0, 0, default, stackalloc char[256]);")
            .NewLine();

        if (useTypeArgument)
        {
            builder.Indent().Append("handler.AppendLiteral(").Append(TypeNameCacheField).Append(");").NewLine();
        }
        else
        {
            BuildAppendLiteral(builder, typeName + head);
        }

        BuildMemberValue(builder, options, members[0]);

        var pending = new StringBuilder();
        for (var i = 1; i < members.Count; i++)
        {
            var member = members[i];
            pending.Append(options.Separator).Append(member.Name).Append(options.Assign);

            FlushLiteral(builder, pending);

            BuildMemberValue(builder, options, member);
        }

        pending.Append(options.InnerSpace).Append(options.CloseBracket);
        FlushLiteral(builder, pending);

        builder
            .Indent()
            .Append("return handler.ToStringAndClear();")
            .NewLine();

        PointerTypes.EndBody(builder, isUnsafe);
    }

    private static void BuildTypeNameCache(SourceBuilder builder, TypeModel type, string typeName, string head)
    {
        builder
            .Indent()
            .Append("private static readonly string ")
            .Append(TypeNameCacheField)
            .Append(" = \"")
            .Append(EscapeString(typeName))
            .Append("<\"");
        var firstParameter = true;
        foreach (var typeParameter in type.TypeParameters)
        {
            if (firstParameter)
            {
                firstParameter = false;
            }
            else
            {
                builder.Append(" + \", \"");
            }

            builder
                .Append(" + ")
                .Append(TypeNameFormatMethod)
                .Append("(typeof(")
                .Append(typeParameter)
                .Append("))");
        }
        builder
            .Append(" + \">")
            .Append(EscapeString(head))
            .Append("\";")
            .NewLine();
        builder.NewLine();

        builder
            .Indent()
            .Append("private static string ")
            .Append(TypeNameFormatMethod)
            .Append("(global::System.Type type)")
            .NewLine();
        builder.BeginScope();

        builder.Indent().Append("if (type.IsArray)").NewLine();
        builder.BeginScope();
        builder
            .Indent()
            .Append("return ")
            .Append(TypeNameFormatMethod)
            .Append("(type.GetElementType()!) + \"[\" + new string(',', type.GetArrayRank() - 1) + \"]\";")
            .NewLine();
        builder.EndScope();

        builder.Indent().Append("var underlying = global::System.Nullable.GetUnderlyingType(type);").NewLine();
        builder.Indent().Append("if (underlying is not null)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return ").Append(TypeNameFormatMethod).Append("(underlying) + \"?\";").NewLine();
        builder.EndScope();

        foreach (var keyword in PrimitiveTypeNames)
        {
            builder
                .Indent()
                .Append("if (type == typeof(")
                .Append(keyword)
                .Append(")) { return \"")
                .Append(keyword)
                .Append("\"; }")
                .NewLine();
        }

        builder.Indent().Append("if (!type.IsGenericType)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("return type.Name;").NewLine();
        builder.EndScope();

        builder.Indent().Append("var name = type.Name;").NewLine();
        builder.Indent().Append("var index = name.IndexOf('`');").NewLine();
        builder.Indent().Append("if (index >= 0) { name = name.Substring(0, index); }").NewLine();
        builder.Indent().Append("var arguments = type.GetGenericArguments();").NewLine();
        builder.Indent().Append("var buffer = new global::System.Text.StringBuilder(name);").NewLine();
        builder.Indent().Append("buffer.Append('<');").NewLine();
        builder.Indent().Append("for (var i = 0; i < arguments.Length; i++)").NewLine();
        builder.BeginScope();
        builder.Indent().Append("if (i > 0) { buffer.Append(\", \"); }").NewLine();
        builder.Indent().Append("buffer.Append(").Append(TypeNameFormatMethod).Append("(arguments[i]));").NewLine();
        builder.EndScope();
        builder.Indent().Append("buffer.Append('>');").NewLine();
        builder.Indent().Append("return buffer.ToString();").NewLine();

        builder.EndScope();
    }

    private static void BuildMemberValue(SourceBuilder builder, OptionModel options, MemberModel member)
    {
        if (!String.IsNullOrEmpty(member.MaskPattern))
        {
            BuildAppendMaskPattern(builder, options, member);
        }
        else if (member.MaskChar != '\0')
        {
            BuildAppendMaskChar(builder, options, member);
        }
        else if (member.HasElements && (options.Collection == CollectionOption.Expand))
        {
            BuildAppendCollection(builder, options, member);
        }
        else if (member.MaxLength > 0)
        {
            BuildAppendMaxLength(builder, options, member);
        }
        else if (member.IsNullAssignable && (options.Null == NullOption.Literal))
        {
            builder
                .Indent()
                .Append(member.IsUndefined ? "if ((object?)this." : "if (this.")
                .Append(CSharpIdentifier.Escape(member.Name))
                .Append(" is not null)")
                .NewLine();
            builder.BeginScope();

            BuildAppendFormatted(builder, member);

            builder.EndScope();
            builder
                .Indent()
                .Append("else")
                .NewLine();
            builder.BeginScope();

            BuildAppendLiteral(builder, options.NullLiteral);

            builder.EndScope();
        }
        else
        {
            BuildAppendFormatted(builder, member);
        }
    }

    private static void BuildAppendCollection(SourceBuilder builder, OptionModel options, MemberModel member)
    {
        if (member.AssignedCondition is not null)
        {
            builder
                .Indent()
                .Append("if (this.")
                .Append(CSharpIdentifier.Escape(member.Name))
                .Append(member.AssignedCondition)
                .Append(")")
                .NewLine();
            builder.BeginScope();

            BuildCollectionBody(builder, options, member);

            builder.EndScope();

            if (options.Null == NullOption.Literal)
            {
                builder
                    .Indent()
                    .Append("else")
                    .NewLine();
                builder.BeginScope();

                BuildAppendLiteral(builder, options.NullLiteral);

                builder.EndScope();
            }
        }
        else
        {
            builder.BeginScope();

            BuildCollectionBody(builder, options, member);

            builder.EndScope();
        }
    }

    private static void BuildCollectionBody(SourceBuilder builder, OptionModel options, MemberModel member)
    {
        var limited = options.CollectionLimit > 0;
        var hasInnerSpace = options.CollectionInnerSpace.Length > 0;

        BuildAppendLiteral(builder, options.CollectionOpenBracket);

        builder
            .Indent()
            .Append(limited || hasInnerSpace ? "var itemIndex = 0;" : "var firstItem = true;")
            .NewLine();
        builder
            .Indent()
            .Append(member.HasDynamicValue ? "foreach (object? item in this." : "foreach (var item in this.")
            .Append(CSharpIdentifier.Escape(member.Name))
            .Append(")")
            .NewLine();
        builder.BeginScope();

        if (limited || hasInnerSpace)
        {
            builder.Indent().Append("if (itemIndex > 0) { handler.AppendLiteral(\"").Append(EscapeString(options.CollectionSeparator)).Append("\"); }");
            if (hasInnerSpace)
            {
                builder.Append(" else { handler.AppendLiteral(\"").Append(EscapeString(options.CollectionInnerSpace)).Append("\"); }");
            }
            builder.NewLine();

            if (limited)
            {
                builder
                    .Indent()
                    .Append("if (itemIndex == ")
                    .Append(options.CollectionLimit.ToString(CultureInfo.InvariantCulture))
                    .Append(") { handler.AppendLiteral(\"")
                    .Append(EllipsisLiteral)
                    .Append("\"); break; }")
                    .NewLine();
            }

            builder.Indent().Append("itemIndex++;").NewLine();
        }
        else
        {
            builder
                .Indent()
                .Append("if (firstItem) { firstItem = false; } else { handler.AppendLiteral(\"")
                .Append(EscapeString(options.CollectionSeparator))
                .Append("\"); }")
                .NewLine();
        }

        if (member.IsElementNullAssignable && (options.Null == NullOption.Literal))
        {
            builder
                .Indent()
                .Append(member.IsElementUndefined ? "if ((object?)item" : "if (item")
                .Append(" is not null) { handler.AppendFormatted(item); } else { handler.AppendLiteral(\"")
                .Append(EscapeString(options.NullLiteral))
                .Append("\"); }")
                .NewLine();
        }
        else
        {
            builder
                .Indent()
                .Append("handler.AppendFormatted(item);")
                .NewLine();
        }

        builder.EndScope();

        if (hasInnerSpace)
        {
            builder
                .Indent()
                .Append("if (itemIndex > 0) { handler.AppendLiteral(\"")
                .Append(EscapeString(options.CollectionInnerSpace))
                .Append("\"); }")
                .NewLine();
        }

        BuildAppendLiteral(builder, options.CollectionCloseBracket);
    }

    private static void BuildAppendFormatted(SourceBuilder builder, MemberModel member)
    {
        builder
            .Indent()
            .Append("handler.AppendFormatted(")
            .Append(member.HasDynamicValue ? "(object?)this." : "this.")
            .Append(CSharpIdentifier.Escape(member.Name));
        if (!String.IsNullOrEmpty(member.Format))
        {
            builder
                .Append(", \"")
                .Append(EscapeString(member.Format!))
                .Append("\"");
        }
        builder
            .Append(");")
            .NewLine();
    }

    private static void BuildAppendMaskChar(SourceBuilder builder, OptionModel options, MemberModel member)
    {
        builder.BeginScope();

        BuildValueLocal(builder, member);
        BuildNullBranch(builder, options);

        builder
            .Indent()
            .Append("handler.AppendFormatted(new string('")
            .Append(EscapeChar(member.MaskChar))
            .Append("', ");
        if (member.MaxLength > 0)
        {
            builder
                .Append("global::System.Math.Min(value.Length, ")
                .Append(member.MaxLength.ToString(CultureInfo.InvariantCulture))
                .Append(")");
        }
        else
        {
            builder.Append("value.Length");
        }
        builder
            .Append("));")
            .NewLine();

        builder.EndScope();

        builder.EndScope();
    }

    private static void BuildAppendMaskPattern(SourceBuilder builder, OptionModel options, MemberModel member)
    {
        var (head, text, tail) = ParseMask(member.MaskPattern!);
        var keep = head + tail;

        // MaxLength is applied after masking
        var headTake = head;
        var maskText = text;
        var tailTake = tail;
        var shortText = text;
        if (member.MaxLength > 0)
        {
            headTake = Math.Min(head, member.MaxLength);
            maskText = Truncate(text, member.MaxLength - headTake);
            tailTake = Math.Min(tail, member.MaxLength - headTake - maskText.Length);
            shortText = Truncate(text, member.MaxLength);
        }

        if (keep == 0)
        {
            if (!member.IsNullAssignable)
            {
                BuildAppendLiteral(builder, shortText);
                return;
            }

            builder.Indent().Append(member.IsUndefined ? "if ((object?)this." : "if (this.").Append(CSharpIdentifier.Escape(member.Name)).Append(" is not null)").NewLine();
            builder.BeginScope();
            BuildAppendLiteral(builder, shortText);
            builder.EndScope();

            if (options.Null == NullOption.Literal)
            {
                builder.Indent().Append("else").NewLine();
                builder.BeginScope();
                BuildAppendLiteral(builder, options.NullLiteral);
                builder.EndScope();
            }

            return;
        }

        builder.BeginScope();

        BuildValueLocal(builder, member);
        BuildNullBranch(builder, options);

        builder
            .Indent()
            .Append("if (value.Length > ")
            .Append(keep.ToString(CultureInfo.InvariantCulture))
            .Append(")")
            .NewLine();
        builder.BeginScope();
        if (headTake > 0)
        {
            builder
                .Indent()
                .Append("handler.AppendFormatted(value.Substring(0, ")
                .Append(headTake.ToString(CultureInfo.InvariantCulture))
                .Append("));")
                .NewLine();
        }
        BuildAppendLiteral(builder, maskText);
        if (tailTake > 0)
        {
            builder
                .Indent()
                .Append("handler.AppendFormatted(value.Substring(value.Length - ")
                .Append(tail.ToString(CultureInfo.InvariantCulture));
            if (tailTake != tail)
            {
                builder.Append(", ").Append(tailTake.ToString(CultureInfo.InvariantCulture));
            }
            builder
                .Append("));")
                .NewLine();
        }
        builder.EndScope();
        builder.Indent().Append("else").NewLine();
        builder.BeginScope();
        BuildAppendLiteral(builder, shortText);
        builder.EndScope();

        builder.EndScope();

        builder.EndScope();
    }

    private static (int Head, string Text, int Tail) ParseMask(string mask)
    {
        var head = 0;
        while ((head < mask.Length) && (mask[head] == MaskKeepChar))
        {
            head++;
        }

        var tail = 0;
        while ((tail < (mask.Length - head)) && (mask[mask.Length - tail - 1] == MaskKeepChar))
        {
            tail++;
        }

        return (head, mask.Substring(head, mask.Length - head - tail), tail);
    }

    private static void BuildAppendMaxLength(SourceBuilder builder, OptionModel options, MemberModel member)
    {
        builder.BeginScope();

        BuildValueLocal(builder, member);
        BuildNullBranch(builder, options);

        builder
            .Indent()
            .Append("if (value.Length > ")
            .Append(member.MaxLength.ToString(CultureInfo.InvariantCulture))
            .Append(")")
            .NewLine();
        builder.BeginScope();
        builder
            .Indent()
            .Append("handler.AppendFormatted(value.Substring(0, ")
            .Append(member.MaxLength.ToString(CultureInfo.InvariantCulture))
            .Append("));")
            .NewLine();
        builder.EndScope();
        builder.Indent().Append("else").NewLine();
        builder.BeginScope();
        builder.Indent().Append("handler.AppendFormatted(value);").NewLine();
        builder.EndScope();

        builder.EndScope();

        builder.EndScope();
    }

    private static void BuildValueLocal(SourceBuilder builder, MemberModel member)
    {
        var name = CSharpIdentifier.Escape(member.Name);
        builder.Indent().Append("var value = ");
        if (!String.IsNullOrEmpty(member.Format))
        {
            builder
                .Append(member.IsFormattable ? "this." : "(object?)this.")
                .Append(name)
                .Append(" is global::System.IFormattable formattable ? formattable.ToString(\"")
                .Append(EscapeString(member.Format!))
                .Append("\", null) : ");
            BuildToString(builder, member, name);
        }
        else
        {
            BuildToString(builder, member, name);
        }
    }

    private static void BuildToString(SourceBuilder builder, MemberModel member, string name)
    {
        if (member.IsUndefined)
        {
            builder.Append("(object?)this.").Append(name).Append(" is not null ? this.").Append(name).Append(".ToString() : null;").NewLine();
            return;
        }

        var isDynamic = member is { HasDynamicValue: true, HasElements: false };
        builder
            .Append(isDynamic ? "((object?)this." : "this.")
            .Append(name)
            .AppendIf(isDynamic, ")")
            .Append(member.IsNullAssignable ? "?.ToString();" : ".ToString();")
            .NewLine();
    }

    private static void BuildNullBranch(SourceBuilder builder, OptionModel options)
    {
        builder.Indent().Append("if (value is null)").NewLine();
        builder.BeginScope();
        if (options.Null == NullOption.Literal)
        {
            BuildAppendLiteral(builder, options.NullLiteral);
        }
        builder.EndScope();
        builder.Indent().Append("else").NewLine();
        builder.BeginScope();
    }

    private static void FlushLiteral(SourceBuilder builder, StringBuilder pending)
    {
        if (pending.Length == 0)
        {
            return;
        }

        BuildAppendLiteral(builder, pending.ToString());
        pending.Clear();
    }

    private static void BuildAppendLiteral(SourceBuilder builder, string literal)
    {
        if (literal.Length == 0)
        {
            return;
        }

        builder
            .Indent()
            .Append("handler.AppendLiteral(\"")
            .Append(EscapeString(literal))
            .Append("\");")
            .NewLine();
    }

    // ------------------------------------------------------------
    // Helper
    // ------------------------------------------------------------

    private static string Truncate(string value, int length) =>
        value.Length > length ? value.Substring(0, length) : value;

    private static string EscapeString(string value)
    {
        var literal = CSharpLiteral.Format(value);
        return literal.Substring(1, literal.Length - 2);
    }

    private static string EscapeChar(char value)
    {
        var literal = CSharpLiteral.Format(value);
        return literal.Substring(1, literal.Length - 2);
    }

    private static string MakeFullName(INamedTypeSymbol symbol, string ns)
    {
        var buffer = new StringBuilder();

        if (!String.IsNullOrEmpty(ns))
        {
            buffer.Append(ns);
            buffer.Append('.');
        }

        foreach (var containingType in symbol.GetContainingTypes())
        {
            buffer.Append(containingType.Name);
            buffer.Append('.');
        }

        buffer.Append(symbol.Name);

        return buffer.ToString();
    }

    // ------------------------------------------------------------
    // Model
    // ------------------------------------------------------------

    // ReSharper disable UnusedMember.Local

    // Type name to write
    private enum TypeNameOption
    {
        None,
        Simple,
        Full
    }

    // Type arguments to include
    private enum TypeArgumentOption
    {
        None,
        Include
    }

    // Null value representation
    private enum NullOption
    {
        Empty,
        Literal
    }

    // Expand collection elements
    private enum CollectionOption
    {
        Raw,
        Expand
    }

    // Members to include
    private enum MemberKindOption
    {
        Property,
        PropertyAndField
    }

    // Bracket enclosing the body or the expanded elements
    private enum BracketOption
    {
        None,
        Brace,
        Parenthesis,
        Square,
        Angle
    }

    // Presence of a single space at that position
    private enum SpaceOption
    {
        None,
        Space
    }

    // ReSharper restore UnusedMember.Local

    private sealed record OptionModel(
        TypeNameOption TypeName,
        TypeArgumentOption TypeArgument,
        NullOption Null,
        string NullLiteral,
        CollectionOption Collection,
        int CollectionLimit,
        MemberKindOption Members,
        string OpenBracket,
        string CloseBracket,
        string InnerSpace,
        string TypeNameSpace,
        string Separator,
        string Assign,
        string CollectionOpenBracket,
        string CollectionCloseBracket,
        string CollectionInnerSpace,
        string CollectionSeparator,
        bool SkipLocalsInit);

    private sealed record ContainingTypeModel(
        string ClassName,
        string Keyword);

    private sealed record MemberModel(
        string Name,
        bool IsField,
        bool HasElements,
        string? AssignedCondition,
        bool IsNullAssignable,
        bool IsElementNullAssignable,
        bool IsUndefined,
        bool IsElementUndefined,
        bool HasDynamicValue,
        string? Format,
        bool IsFormattable,
        int MaxLength,
        char MaskChar,
        string? MaskPattern,
        bool IsWritable,
        bool IsUnsafe);

    private sealed record TypeModel(
        string Namespace,
        EquatableArray<ContainingTypeModel> ContainingTypes,
        string ClassName,
        string Keyword,
        string SimpleName,
        string FullName,
        EquatableArray<string> TypeParameters,
        EquatableArray<MemberModel> Members,
        string HintName,
        string DisplayName) : IGeneratedType;

    private sealed record TargetModel(
        TypeModel Type,
        EquatableArray<DiagnosticInfo> FieldDiagnostics) : IGeneratedType
    {
        public string HintName => Type.HintName;

        public string DisplayName => Type.DisplayName;
    }
}
