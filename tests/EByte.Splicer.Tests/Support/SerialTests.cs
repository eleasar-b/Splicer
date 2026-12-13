namespace EByte.Splicer.Tests.Support;

/// <summary>
/// Groups the tests that observe the garbage collector or static sample state, so they never run in parallel.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialTests
{
    /// <summary>The collection name.</summary>
    public const string Name = "Serial";
}
