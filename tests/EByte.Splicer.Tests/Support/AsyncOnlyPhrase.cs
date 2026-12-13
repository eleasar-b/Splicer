using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests.Support;

/// <summary>A transient host service that can only be disposed asynchronously and has such a dependency too.</summary>
/// <param name="asyncOnlyResource">The dependency.</param>
internal sealed class AsyncOnlyPhrase(AsyncOnlyResource asyncOnlyResource) : IGreetingPhrase, IAsyncDisposable
{
    private static int _disposed;

    /// <summary>Gets how many instances were disposed.</summary>
    public static int Disposed => _disposed;

    /// <inheritdoc />
    public string Phrase => asyncOnlyResource.Text;

    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref _disposed);
        return ValueTask.CompletedTask;
    }
}
