namespace EByte.Splicer.Tests.Support;

/// <summary>A host service that keeps whatever it is given, to cause a leak through a host service.</summary>
internal sealed class LeakHolder
{
    /// <summary>Gets the objects held.</summary>
    public List<object> Items { get; } = [];
}
