namespace Splicer.AspNetCore;

/// <summary>
/// Endpoint metadata that names the plug-in an endpoint belongs to. Every plug-in endpoint has it,
/// e.g. <c>context.GetEndpoint()?.Metadata.GetMetadata&lt;PluginEndpointMetadata&gt;()</c>.
/// </summary>
/// <param name="pluginId">The id of the plug-in that mapped the endpoint.</param>
public sealed class PluginEndpointMetadata(string pluginId)
{
    /// <summary>Gets the id of the plug-in that mapped the endpoint.</summary>
    public string PluginId { get; } = pluginId;

    /// <inheritdoc />
    public override string ToString() => $"Plug-in: {PluginId}";
}
