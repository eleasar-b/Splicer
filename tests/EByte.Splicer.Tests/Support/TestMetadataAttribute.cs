namespace EByte.Splicer.Tests.Support;

/// <summary>An assembly attribute with arguments of every kind, for the tests of <see cref="AssemblyAttributeData"/>.</summary>
/// <param name="tags">An array argument.</param>
/// <param name="type">A type argument.</param>
/// <param name="attributeTargets">An enum argument.</param>
[AttributeUsage(AttributeTargets.Assembly)]
public sealed class TestMetadataAttribute(string[] tags, Type type, AttributeTargets attributeTargets) : Attribute
{
    /// <summary>Gets the array argument.</summary>
    public IReadOnlyList<string> Tags { get; } = tags;

    /// <summary>Gets the type argument.</summary>
    public Type Type { get; } = type;

    /// <summary>Gets the enum argument.</summary>
    public AttributeTargets Targets { get; } = attributeTargets;

    /// <summary>Gets or sets a named argument.</summary>
    public int Count { get; set; }
}
