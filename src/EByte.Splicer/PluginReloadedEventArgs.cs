namespace EByte.Splicer;

/// <summary>Event data for <see cref="PluginWatcher.Reloaded"/>.</summary>
/// <param name="directory">The plug-in folder that changed.</param>
/// <param name="unloadResult">The plug-ins that were unloaded, or null if the folder was new.</param>
/// <param name="loaded">The plug-ins that were loaded; empty if the folder was removed.</param>
public sealed class PluginReloadedEventArgs(string directory, UnloadResult? unloadResult, IReadOnlyList<PluginDescriptor> loaded) : EventArgs
{
    /// <summary>Gets the plug-in folder that changed.</summary>
    public string Directory { get; } = directory;

    /// <summary>
    /// Gets the plug-ins that were unloaded (the old generation), or null if the folder was new.
    /// Use <see cref="UnloadResult.WaitForCollection"/> to check that they are gone.
    /// </summary>
    public UnloadResult? Unloaded { get; } = unloadResult;

    /// <summary>Gets the plug-ins that were loaded; empty if the folder was removed.</summary>
    public IReadOnlyList<PluginDescriptor> Loaded { get; } = loaded;
}
