namespace BunnyTail.CommonCode.Generator;

using Microsoft.CodeAnalysis;

using SourceGenerateHelper;

internal static class Diagnostics
{
    // Common (00xx)

    public static DiagnosticDescriptor HintNameCollision { get; } = new(
        id: "BTCC0001",
        title: "Type name differs only in case",
        messageFormat: "[{0}] type name differs only in case from another type, and its source is not generated. type=[{1}], other=[{2}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    // ToString (01xx)

    public static DiagnosticDescriptor InvalidTypeDefinition { get; } = new(
        id: "BTCC0101",
        title: "Invalid type definition",
        messageFormat: "[GenerateToString] type and its containing types must be partial, and the type must not be file-local. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor ToStringSealed { get; } = new(
        id: "BTCC0102",
        title: "ToString sealed in a base type",
        messageFormat: "ToString is sealed in a base type, and cannot be generated. type=[{0}], base=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor ToStringMemberNotWritable { get; } = new(
        id: "BTCC0103",
        title: "Member of a ref struct or pointer type",
        messageFormat: "Member of a ref struct or pointer type cannot be written, exclude it with [IgnoreToString]. member=[{0}], type=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor InvalidPropertyValue { get; } = new(
        id: "BTCC0104",
        title: "Invalid MSBuild property value",
        messageFormat: "MSBuild property value is not valid, and the default is used. property=[{0}], value=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor ToStringFormatOnIgnored { get; } = new(
        id: "BTCC0105",
        title: "ToStringFormat on an ignored member",
        messageFormat: "Member is excluded by [IgnoreToString]. member=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor ToStringMaskConflict { get; } = new(
        id: "BTCC0106",
        title: "Conflicting mask settings",
        messageFormat: "MaskChar is overridden by MaskPattern. member=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor ToStringFormatNoEffect { get; } = new(
        id: "BTCC0107",
        title: "ToStringFormat has no effect",
        messageFormat: "[ToStringFormat] has no effective setting. member=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor ToStringFormatNotSupported { get; } = new(
        id: "BTCC0108",
        title: "Format not used by the member type",
        messageFormat: "Member type does not implement IFormattable, and the format has no effect. member=[{0}], type=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    // Equality (02xx)

    public static DiagnosticDescriptor EqualityInvalidTypeDefinition { get; } = new(
        id: "BTCC0201",
        title: "Invalid type for GenerateEquality",
        messageFormat: "[GenerateEquality] type and its containing types must be partial, and the type must not be file-local. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor EqualityPropertyNotComparable { get; } = new(
        id: "BTCC0202",
        title: "Property of a ref struct or pointer type",
        messageFormat: "Property of a ref struct or pointer type cannot be compared, exclude it with [IgnoreEquality]. property=[{0}], type=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor EqualityNoProperties { get; } = new(
        id: "BTCC0203",
        title: "No equality properties found",
        messageFormat: "No public properties for equality. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor EqualityBaseNotOverridable { get; } = new(
        id: "BTCC0204",
        title: "Equals not overridable in a base type",
        messageFormat: "Equals of a base type cannot be overridden. type=[{0}], base=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    // DeepClone (03xx)

    public static DiagnosticDescriptor DeepCloneInvalidTypeDefinition { get; } = new(
        id: "BTCC0301",
        title: "Invalid type for GenerateDeepClone",
        messageFormat: "[GenerateDeepClone] type and its containing types must be partial, and the type must not be file-local. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor DeepCloneRefStruct { get; } = new(
        id: "BTCC0302",
        title: "GenerateDeepClone on a ref struct",
        messageFormat: "[GenerateDeepClone] cannot be used on a ref struct. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor DeepCloneUnion { get; } = new(
        id: "BTCC0303",
        title: "GenerateDeepClone on a union",
        messageFormat: "[GenerateDeepClone] cannot be used on a union. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor DeepCloneNotImplementIDeepCloneable { get; } = new(
        id: "BTCC0304",
        title: "Type does not implement IDeepCloneable",
        messageFormat: "[GenerateDeepClone] type must implement IDeepCloneable<T>. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor DeepCloneMemberShared { get; } = new(
        id: "BTCC0305",
        title: "Member value shared",
        messageFormat: "Member is not deep cloned, and its value is shared. member=[{0}], type=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor DeepCloneMemberNotCloned { get; } = new(
        id: "BTCC0306",
        title: "Member value not cloned",
        messageFormat: "Member value is not cloned. member=[{0}], type=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    public static DiagnosticDescriptor DeepCloneElementsNotCloned { get; } = new(
        id: "BTCC0307",
        title: "Elements of the base type not cloned",
        messageFormat: "Elements held by the base type are not cloned. type=[{0}], base=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    // DelegateTo (04xx)

    public static DiagnosticDescriptor DelegateToInvalidTypeDefinition { get; } = new(
        id: "BTCC0401",
        title: "Invalid type for GenerateDelegateTo",
        messageFormat: "[GenerateDelegateTo] type and its containing types must be partial, and the type must not be file-local. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor DelegateToInvalidInterfaceType { get; } = new(
        id: "BTCC0402",
        title: "Invalid InterfaceType for [DelegateTo]",
        messageFormat: "[DelegateTo] InterfaceType is not implemented. member=[{0}], interfaceType=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor DelegateToNoDelegateField { get; } = new(
        id: "BTCC0403",
        title: "No [DelegateTo] field or property found",
        messageFormat: "No member has [DelegateTo]. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor DelegateToSharedInterface { get; } = new(
        id: "BTCC0404",
        title: "Interface delegated to multiple members",
        messageFormat: "Interface is delegated only to the first member. type=[{0}], interface=[{1}], member=[{2}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Warning,
        isEnabledByDefault: true);

    // CompareTo (05xx)

    public static DiagnosticDescriptor CompareToInvalidTypeDefinition { get; } = new(
        id: "BTCC0501",
        title: "Invalid type for GenerateCompareTo",
        messageFormat: "[GenerateCompareTo] type and its containing types must be partial, and the type must not be file-local. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor CompareToKeyNotComparable { get; } = new(
        id: "BTCC0502",
        title: "Key type not comparable",
        messageFormat: "Key type implements neither IComparable<T> nor IComparable, or is a ref struct, and cannot be compared. member=[{0}], type=[{1}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);

    public static DiagnosticDescriptor CompareToNoKeys { get; } = new(
        id: "BTCC0503",
        title: "No [CompareKey] members found",
        messageFormat: "No public property or field has [CompareKey]. type=[{0}]",
        category: "Usage",
        defaultSeverity: DiagnosticSeverity.Error,
        isEnabledByDefault: true,
        customTags: DiagnosticTags.NotSuppressible);
}
