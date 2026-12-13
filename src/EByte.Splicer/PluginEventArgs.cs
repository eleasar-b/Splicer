namespace EByte.Splicer;

/// <summary>Event data for the plug-in events of <see cref="PluginHost"/>.</summary>
/// <param name="pluginDescriptor">The plug-in the event is about.</param>
public sealed class PluginEventArgs(PluginDescriptor pluginDescriptor) : EventArgs
{
    /// <summary>Gets the plug-in the event is about.</summary>
    public PluginDescriptor Plugin { get; } = pluginDescriptor;
}
