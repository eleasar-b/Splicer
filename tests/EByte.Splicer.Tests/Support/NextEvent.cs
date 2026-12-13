namespace EByte.Splicer.Tests.Support;

/// <summary>Waits for the next occurrence of an event.</summary>
internal static class NextEvent
{
    /// <summary>Gets a task that completes with the event's arguments the next time it is raised.</summary>
    /// <typeparam name="T">The event arguments.</typeparam>
    /// <param name="subscribe">Adds the given handler to the event.</param>
    /// <returns>The task.</returns>
    public static Task<T> Of<T>(Action<EventHandler<T>> subscribe)
    {
        var next = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        subscribe((_, e) => next.TrySetResult(e));
        return next.Task;
    }
}
