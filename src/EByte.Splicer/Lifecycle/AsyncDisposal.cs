namespace EByte.Splicer.Lifecycle;

/// <summary>Disposes asynchronously disposable objects from synchronous code.</summary>
internal static class AsyncDisposal
{
    /// <summary>
    /// Runs <see cref="IAsyncDisposable.DisposeAsync"/> on the thread pool and waits for it. Waiting
    /// directly could deadlock on a thread with a <see cref="SynchronizationContext"/> (WPF, WinForms)
    /// when plug-in code awaits without <c>ConfigureAwait(false)</c>.
    /// </summary>
    /// <param name="asyncDisposable">The object to dispose.</param>
    public static void Wait(IAsyncDisposable asyncDisposable)
    {
        Task.Run(() => asyncDisposable.DisposeAsync().AsTask()).GetAwaiter().GetResult();
    }
}
