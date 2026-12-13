namespace EByte.Splicer.Tests.Support;

/// <summary>An <see cref="IValueSource{T}"/> that counts how often it is created.</summary>
internal sealed class CountingValueSource : IValueSource<long>
{
    private static int _created;

    /// <summary>Initializes a new instance and counts it.</summary>
    public CountingValueSource()
    {
        Interlocked.Increment(ref _created);
    }

    /// <summary>Gets the number of instances created so far.</summary>
    public static int Created => Volatile.Read(ref _created);

    /// <inheritdoc />
    public string Name => "counting";
}
