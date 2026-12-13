using System.Diagnostics;

namespace EByte.Splicer.Watching;

/// <summary>Raises the events of <see cref="PluginWatcher"/> on its timer thread.</summary>
internal static class WatcherEvents
{
    /// <summary>Raises an event; a failing handler is written to <see cref="Trace"/>.</summary>
    /// <typeparam name="TArgs">The event data type.</typeparam>
    /// <param name="sender">The watcher.</param>
    /// <param name="handler">The event's handlers.</param>
    /// <param name="args">The event data.</param>
    public static void Raise<TArgs>(object sender, EventHandler<TArgs>? handler, TArgs args)
    {
        try
        {
            handler?.Invoke(sender, args);
        }
        catch (Exception ex)
        {
            // An exception on the timer thread would end the process.
            Trace.TraceError($"Splicer: a PluginWatcher event handler failed: {ex}");
        }
    }
}
