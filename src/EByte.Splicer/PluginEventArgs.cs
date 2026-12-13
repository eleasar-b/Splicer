namespace EByte.Splicer;

/// <summary>Event data for the plug-in events of <see cref="PluginHost"/>.</summary>
/// <param name="plugin">The plug-in the event is about.</param>
public sealed class PluginEventArgs(PluginDescriptor plugin) : EventArgs
{
    /// <summary>Gets the plug-in the event is about.</summary>
    public PluginDescriptor Plugin { get; } = plugin;
}
