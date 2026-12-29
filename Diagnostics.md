# Diagnostics

## Common

| ID | Severity | Description | How to fix |
|---|---|---|---|
| BTCC0001 | ❌ Error | The name of a generated type differs only in case from another in the same namespace, so its source is not generated (generated file names are compared ignoring case) | Rename one of the types |

## ToString

| ID | Severity | Description | How to fix |
|---|---|---|---|
| BTCC0101 | ❌ Error | `[GenerateToString]` type or a type containing it is not declared partial, or the type is `file`-local | Declare the type and its containing types as `partial`, and the type without `file` |
| BTCC0102 | ❌ Error | A base type seals `ToString()`, so it cannot be generated | Remove `[GenerateToString]`, or unseal `ToString()` in the base type |
| BTCC0103 | ❌ Error | A member of a pointer type, of a ref struct type other than `Span<char>` / `ReadOnlySpan<char>`, or of a type parameter with `allows ref struct`, cannot be written | Mark the member with `[IgnoreToString]` |
| BTCC0104 | ⚠️ Warning | A `CommonCodeGeneratorToString*` MSBuild property has a value that cannot be read, so its default is used | Set one of the values listed in the README |
| BTCC0105 | ⚠️ Warning | `[ToStringFormat]` has no effect because the member is excluded by `[IgnoreToString]` | Remove `[ToStringFormat]`, or remove `[IgnoreToString]` |
| BTCC0106 | ⚠️ Warning | `MaskChar` has no effect because `MaskPattern` takes precedence | Remove `MaskChar`, or remove `MaskPattern` |
| BTCC0107 | ⚠️ Warning | `[ToStringFormat]` has no effective setting | Set a format option, or remove the attribute |
| BTCC0108 | ⚠️ Warning | The format of `[ToStringFormat]` has no effect because the member type does not implement `IFormattable` | Remove the format |

## Equality

| ID | Severity | Description | How to fix |
|---|---|---|---|
| BTCC0201 | ❌ Error | `[GenerateEquality]` type or a type containing it is not declared partial, or the type is `file`-local | Declare the type and its containing types as `partial`, and the type without `file` |
| BTCC0202 | ❌ Error | A property of a ref struct or pointer type, or of a type parameter with `allows ref struct`, cannot be compared. The elements of a collection are also checked when `DeepCollectionEquality` is set | Mark the property with `[IgnoreEquality]` |
| BTCC0203 | ❌ Error | Type has no public property to compare | Add a public property, or remove `[GenerateEquality]` |
| BTCC0204 | ⚠️ Warning | `Equals(TBase)`, or `Equals(TSelf)` where `TSelf` is the type itself, of a base type is not virtual or is sealed, so it cannot be overridden (values compared as the base type ignore the properties of the derived type) | Make that `Equals` of the base type `virtual`, or rebuild a generated base type with the current version |

## DeepClone

| ID | Severity | Description | How to fix |
|---|---|---|---|
| BTCC0301 | ❌ Error | `[GenerateDeepClone]` type or a type containing it is not declared partial, or the type is `file`-local | Declare the type and its containing types as `partial`, and the type without `file` |
| BTCC0302 | ❌ Error | `[GenerateDeepClone]` is used on a ref struct, which cannot implement `IDeepCloneable<T>` | Remove `[GenerateDeepClone]` |
| BTCC0303 | ❌ Error | `[GenerateDeepClone]` type does not implement `IDeepCloneable<T>` | Implement `IDeepCloneable<T>` on the type |
| BTCC0304 | ⚠️ Warning | Member type does not implement `IDeepCloneable<T>` whose `T` is assignable to the member, the member is a struct of the same project or a tuple that holds an array, a `List<T>`, or an `IDeepCloneable<T>` without implementing it, the member can refer back to this type, or the member has no field of its own and its setter writes into another member whose value is shared (the value is copied shallow) | Implement `IDeepCloneable<T>` on the member type, or mark the member with `[ShallowClone]` to share the value or `[IgnoreClone]` to leave it out. To clone a member that can refer back, mark the reference to this type instead |
| BTCC0305 | ⚠️ Warning | Non-public member is a reference or a native handle that cannot be cloned, the member can refer back to this type, or its field cannot be found or written (the value is not cloned, and the clone keeps the value set by its constructor) | Mark the member with `[ShallowClone]` to share the value or `[IgnoreClone]` to leave it out, give the property a setter that the type can call, or suppress the warning when the value is not needed. To clone a member that can refer back, mark the reference to this type instead |
| BTCC0306 | ❌ Error | `[GenerateDeepClone]` is used on a `union`, whose value cannot be deep cloned by the generated code | Remove `[GenerateDeepClone]`, and write `DeepClone` by hand if it is needed |
| BTCC0307 | ⚠️ Warning | Type derives from a collection of another assembly whose elements cannot be copied: the collection is not a writable `ICollection<T>` (the clone has only the elements added by its constructor), or the type has no constructor callable without arguments (the clone shares the elements' storage) | Add a constructor callable without arguments, hold the collection in a member instead of deriving from it, or write `DeepClone` by hand |

## DelegateTo

| ID | Severity | Description | How to fix |
|---|---|---|---|
| BTCC0401 | ❌ Error | `[GenerateDelegateTo]` type or a type containing it is not declared partial, or the type is `file`-local | Declare the type and its containing types as `partial`, and the type without `file` |
| BTCC0402 | ❌ Error | `[DelegateTo]` `InterfaceType` is not an interface implemented by the delegate member type | Specify an interface that the delegate member type implements |
| BTCC0403 | ❌ Error | Type has no field or property marked with `[DelegateTo]` | Mark a field or property with `[DelegateTo]` |
| BTCC0404 | ⚠️ Warning | Two or more members marked with `[DelegateTo]` have the same interface, which is delegated only to the first one | Implement the interface members by hand, or suppress the warning if the first member is intended |

## CompareTo

| ID | Severity | Description | How to fix |
|---|---|---|---|
| BTCC0501 | ❌ Error | `[GenerateCompareTo]` type or a type containing it is not declared partial, or the type is `file`-local | Declare the type and its containing types as `partial`, and the type without `file` |
| BTCC0502 | ❌ Error | Key type is a struct, a sealed class or an array that implements neither `IComparable<T>` nor `IComparable`, or a ref struct, a pointer or a type parameter with `allows ref struct`, so `Comparer<T>.Default` cannot compare it (it throws at run time) | Implement `IComparable<T>` on the key type, or use another key |
| BTCC0503 | ❌ Error | Type has no public property or field marked with `[CompareKey]` | Mark at least one public property or field with `[CompareKey]` |
