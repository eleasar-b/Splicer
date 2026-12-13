namespace EByte.Splicer.Samples.TodoApi;

/// <summary>A scoped service: one instance per request, disposed when the request ends.</summary>
public sealed class RequestStamp : IDisposable
{
    private static int _created;
    private static int _disposed;

    /// <summary>Initializes a new instance and gives it the next number.</summary>
    public RequestStamp()
    {
        Number = Interlocked.Increment(ref _created);
    }

    /// <summary>Gets the number of instances disposed so far, across all requests.</summary>
    public static int Disposed => Volatile.Read(ref _disposed);

    /// <summary>Gets this instance's number.</summary>
    public int Number { get; }

    /// <inheritdoc />
    public void Dispose()
    {
        Interlocked.Increment(ref _disposed);
    }
}
