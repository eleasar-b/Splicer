using System.Collections.Concurrent;
using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests.Support;

/// <summary>A greeting phrase the host makes for one plug-in; remembers which ones were disposed.</summary>
/// <param name="pluginKey">The plug-in it was made for.</param>
internal sealed class PluginPhrase(string pluginKey) : IGreetingPhrase, IDisposable
{
    /// <summary>Gets the keys of the plug-ins whose phrase was disposed.</summary>
    public static ConcurrentQueue<string> Disposed { get; } = new();

    /// <inheritdoc />
    public string Phrase { get; } = "Hello from " + pluginKey;

    /// <inheritdoc />
    public void Dispose()
    {
        Disposed.Enqueue(pluginKey);
    }
}
