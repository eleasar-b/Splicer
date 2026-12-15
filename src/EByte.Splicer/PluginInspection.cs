namespace EByte.Splicer;

/// <summary>
/// The result of inspecting one plug-in folder with <see cref="PluginHost.InspectAll"/>: either its
/// descriptor or the reason it cannot be read. Nothing is loaded to get it.
/// </summary>
public sealed class PluginInspection
{
    internal PluginInspection(string directory, PluginDescriptor? descriptor, string? error)
    {
        Directory = directory;
        Descriptor = descriptor;
        Error = error;
    }

    /// <summary>Gets the full path of the plug-in folder.</summary>
    public string Directory { get; }

    /// <summary>Gets the folder's descriptor, or null if it cannot be read (see <see cref="Error"/>).</summary>
    public PluginDescriptor? Descriptor { get; }

    /// <summary>Gets why the folder cannot be read, or null if <see cref="Descriptor"/> is set.</summary>
    public string? Error { get; }
}
