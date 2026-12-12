using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;

namespace Splicer.AspNetCore;

/// <summary>The endpoints of one plug-in. Dropped when the plug-in is unloaded.</summary>
/// <param name="pluginId">The plug-in id.</param>
/// <param name="services">The plug-in's own service provider; each request gets a scope of it.</param>
/// <param name="json">The plug-in's own JSON options.</param>
internal sealed class PluginEndpointSet(string pluginId, IServiceProvider services, IOptions<JsonOptions> json)
{
    /// <summary>Gets the plug-in id.</summary>
    public string PluginId { get; } = pluginId;

    /// <summary>Gets the plug-in's own service provider.</summary>
    public IServiceProvider Services { get; } = services;

    /// <summary>Gets the plug-in's own copy of the host's JSON options.</summary>
    public IOptions<JsonOptions> Json { get; } = json;

    /// <summary>Gets the requests that are running in the plug-in's endpoints.</summary>
    public InFlightRequests Requests { get; } = new();

    /// <summary>Gets or sets the plug-in's endpoints, as the host's routing sees them.</summary>
    public IReadOnlyList<Endpoint> Endpoints { get; set; } = [];
}
