namespace EByte.Splicer;

/// <summary>Event data for <see cref="PluginWatcher.ReloadFailed"/>.</summary>
/// <param name="directory">The plug-in folder that changed.</param>
/// <param name="exception">Why it could not be loaded.</param>
public sealed class PluginReloadFailedEventArgs(string directory, Exception exception) : EventArgs
{
    /// <summary>Gets the plug-in folder that changed.</summary>
    public string Directory { get; } = directory;

    /// <summary>Gets why the folder could not be loaded.</summary>
    public Exception Error { get; } = exception;
}
