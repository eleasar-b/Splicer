namespace EByte.Splicer.AspNetCore.Requests;

/// <summary>What a plug-in controller's request needs from its plug-in. Dropped when the plug-in is unloaded.</summary>
/// <param name="pluginKey">The plug-in key.</param>
/// <param name="serviceProvider">The plug-in's own service provider; each request gets a scope of it.</param>
internal sealed class PluginRequests(string pluginKey, IServiceProvider serviceProvider)
{
    /// <summary>Gets the plug-in key.</summary>
    public string PluginKey { get; } = pluginKey;

    /// <summary>Gets the plug-in's own service provider.</summary>
    public IServiceProvider Services { get; } = serviceProvider;

    /// <summary>Gets the requests that are running in the plug-in's controllers.</summary>
    public InFlightRequests InFlight { get; } = new();
}
