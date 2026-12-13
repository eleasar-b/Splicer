namespace EByte.Splicer.AspNetCore;

/// <summary>
/// Endpoint metadata that names the plug-in an endpoint belongs to. Every endpoint of a plug-in controller has it,
/// e.g. <c>context.GetEndpoint()?.Metadata.GetMetadata&lt;PluginEndpointMetadata&gt;()</c>.
/// </summary>
/// <param name="pluginKey">The key of the plug-in that provides the controller.</param>
public sealed class PluginEndpointMetadata(string pluginKey)
{
    /// <summary>Gets the key of the plug-in that provides the controller.</summary>
    public string PluginKey { get; } = pluginKey;

    /// <inheritdoc />
    public override string ToString()
    {
        return $"Plug-in: {PluginKey}";
    }
}
