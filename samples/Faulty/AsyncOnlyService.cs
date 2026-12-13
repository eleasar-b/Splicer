using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Samples.Faulty;

/// <summary>Implements only <see cref="IAsyncDisposable"/>; <c>ServiceProvider.Dispose</c> would throw on it.</summary>
public sealed class AsyncOnlyService : IAsyncDisposable
{
    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        HostEvents.ReportDisposed();
        return ValueTask.CompletedTask;
    }
}
