namespace EByte.Splicer;

/// <summary>Event data for <see cref="IExtensions{T}.Changed"/>.</summary>
/// <param name="pluginKey">The key of the plug-in that was loaded or is being unloaded.</param>
/// <param name="change">What happened.</param>
public sealed class ExtensionsChangedEventArgs(string pluginKey, ExtensionChange change) : EventArgs
{
    /// <summary>Gets the key of the plug-in that was loaded or is being unloaded.</summary>
    public string PluginKey { get; } = pluginKey;

    /// <summary>Gets what happened.</summary>
    public ExtensionChange Change { get; } = change;
}
