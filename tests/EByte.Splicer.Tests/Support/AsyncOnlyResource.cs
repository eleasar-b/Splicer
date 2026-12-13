namespace EByte.Splicer.Tests.Support;

/// <summary>A transient host service that can only be disposed asynchronously; not exposed to plug-ins.</summary>
internal sealed class AsyncOnlyResource : IAsyncDisposable
{
    private static int _disposed;

    /// <summary>Gets how many instances were disposed.</summary>
    public static int Disposed => _disposed;

    /// <summary>Gets the greeting.</summary>
    public string Text { get; } = "Hey";

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref _disposed);
        return ValueTask.CompletedTask;
    }
}
