namespace Splicer.AspNetCore;

/// <summary>Options for the controllers that plug-ins add to an ASP.NET Core application.</summary>
public sealed class PluginControllerOptions
{
    /// <summary>
    /// Gets or sets how long unloading a plug-in waits for its in-flight requests after its controllers
    /// were removed. When the time is up, the plug-in is unloaded anyway and a warning is logged; the
    /// requests that are still running keep the plug-in in memory until they end. Defaults to ten seconds.
    /// </summary>
    public TimeSpan DrainTimeout { get; set; } = TimeSpan.FromSeconds(10);
}
