namespace EByte.Splicer.Tests.Support;

/// <summary>An <see cref="IValueSource{T}"/> that counts how often it is created.</summary>
internal sealed class CountingValueSource : IValueSource<long>
{
    private static int s_created;

    /// <summary>Initializes a new instance and counts it.</summary>
    public CountingValueSource() => Interlocked.Increment(ref s_created);

    /// <summary>Gets the number of instances created so far.</summary>
    public static int Created => Volatile.Read(ref s_created);

    /// <inheritdoc />
    public string Name => "counting";
}
