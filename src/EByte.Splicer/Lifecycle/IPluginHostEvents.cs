namespace EByte.Splicer.Lifecycle;

/// <summary>Raises the public events of <see cref="PluginHost"/>.</summary>
internal interface IPluginHostEvents
{
    /// <summary>Raises <see cref="PluginHost.PluginLoaded"/>.</summary>
    /// <param name="plugin">The plug-in.</param>
    void OnLoaded(PluginDescriptor plugin);

    /// <summary>Raises <see cref="PluginHost.PluginUnloading"/>.</summary>
    /// <param name="plugin">The plug-in.</param>
    void OnUnloading(PluginDescriptor plugin);

    /// <summary>Raises <see cref="PluginHost.PluginUnloaded"/>.</summary>
    /// <param name="plugin">The plug-in.</param>
    void OnUnloaded(PluginDescriptor plugin);
}
