using System.Diagnostics;

namespace Splicer.AspNetCore;

/// <summary>Counts the requests that are running in one plug-in's endpoints and waits for them to end.</summary>
internal sealed class InFlightRequests
{
    private int _count;
    private int _closed;

    /// <summary>Gets the number of requests that are running.</summary>
    public int Count => Volatile.Read(ref _count);

    /// <summary>Registers a request, unless the plug-in is being unloaded.</summary>
    /// <returns>True if the request may run; then <see cref="Exit"/> must be called when it ends.</returns>
    public bool TryEnter()
    {
        // Interlocked operations are full fences: either Drain sees this request, or this request
        // sees that Drain has closed the door.
        Interlocked.Increment(ref _count);
        if (Volatile.Read(ref _closed) == 0)
        {
            return true;
        }

        Exit();
        return false;
    }

    /// <summary>Marks a request as finished.</summary>
    public void Exit() => Interlocked.Decrement(ref _count);

    /// <summary>Lets no new request in and waits until the running ones have finished.</summary>
    /// <param name="timeout">How long to wait.</param>
    /// <returns>True if no request is running any more.</returns>
    public bool Drain(TimeSpan timeout)
    {
        Interlocked.Exchange(ref _closed, 1);
        var clock = Stopwatch.StartNew();
        while (Volatile.Read(ref _count) > 0)
        {
            if (clock.Elapsed >= timeout)
            {
                return false;
            }

            Thread.Sleep(5);
        }

        return true;
    }
}
