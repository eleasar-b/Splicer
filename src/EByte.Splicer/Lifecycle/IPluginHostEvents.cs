namespace EByte.Splicer.Lifecycle;

/// <summary>Raises the public events of <see cref="PluginHost"/>.</summary>
internal interface IPluginHostEvents
{
    /// <summary>Raises <see cref="PluginHost.PluginLoaded"/>.</summary>
    /// <param name="pluginDescriptor">The plug-in.</param>
    void OnLoaded(PluginDescriptor pluginDescriptor);

    /// <summary>Raises <see cref="PluginHost.PluginUnloading"/>.</summary>
    /// <param name="pluginDescriptor">The plug-in.</param>
    void OnUnloading(PluginDescriptor pluginDescriptor);

    /// <summary>Raises <see cref="PluginHost.PluginUnloaded"/>.</summary>
    /// <param name="pluginDescriptor">The plug-in.</param>
    void OnUnloaded(PluginDescriptor pluginDescriptor);
}
