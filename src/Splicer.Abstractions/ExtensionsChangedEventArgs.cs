namespace Splicer;

/// <summary>Event data for <see cref="IExtensions{T}.Changed"/>.</summary>
/// <param name="pluginId">The id of the plug-in that was loaded or is being unloaded.</param>
/// <param name="change">What happened.</param>
public sealed class ExtensionsChangedEventArgs(string pluginId, ExtensionChange change) : EventArgs
{
    /// <summary>Gets the id of the plug-in that was loaded or is being unloaded.</summary>
    public string PluginId { get; } = pluginId;

    /// <summary>Gets what happened.</summary>
    public ExtensionChange Change { get; } = change;
}
