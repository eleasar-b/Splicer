using Samples.HostContracts;

namespace Faulty;

/// <summary>Implements only <see cref="IAsyncDisposable"/>; <c>ServiceProvider.Dispose</c> would throw on it.</summary>
internal sealed class AsyncOnlyService : IAsyncDisposable
{
    /// <inheritdoc />
    public ValueTask DisposeAsync()
    {
        HostEvents.ReportDisposed();
        return ValueTask.CompletedTask;
    }
}
