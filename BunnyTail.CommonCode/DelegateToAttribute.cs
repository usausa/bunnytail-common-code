namespace BunnyTail.CommonCode;

[AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
public sealed class DelegateToAttribute : Attribute
{
    public Type? InterfaceType { get; set; }
}
