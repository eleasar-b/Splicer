using Microsoft.AspNetCore.Http;

namespace EByte.Splicer.AspNetCore.Tests.Support;

/// <summary>An endpoint filter that names the endpoint's plug-in in a response header.</summary>
internal static class PluginHeaderFilter
{
    /// <summary>The response header.</summary>
    public const string HeaderName = "X-Plugin";

    /// <summary>Adds the header and runs the endpoint.</summary>
    /// <param name="endpointFilterInvocationContext">The invocation context.</param>
    /// <param name="next">The endpoint.</param>
    /// <returns>The endpoint's result.</returns>
    public static ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext endpointFilterInvocationContext, EndpointFilterDelegate next)
    {
        var pluginEndpointMetadata = endpointFilterInvocationContext.HttpContext.GetEndpoint()?.Metadata.GetMetadata<PluginEndpointMetadata>();
        endpointFilterInvocationContext.HttpContext.Response.Headers[HeaderName] = pluginEndpointMetadata?.PluginKey ?? "none";
        return next(endpointFilterInvocationContext);
    }
}
