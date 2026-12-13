using System.Runtime.CompilerServices;
using EByte.Splicer.AspNetCore.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.AspNetCore.Requests;

/// <summary>Runs requests to plug-in controllers in the plug-in's container.</summary>
internal static class PluginRequestHandler
{
    /// <summary>Wraps an endpoint's request delegate with request counting and the plug-in's request scope.</summary>
    /// <param name="inner">The endpoint's own request delegate.</param>
    /// <param name="pluginRequests">The plug-in.</param>
    /// <param name="template">The route template, kept for logging and metrics.</param>
    /// <param name="displayName">The endpoint's display name.</param>
    /// <returns>The wrapped request delegate.</returns>
    public static RequestDelegate Wrap(RequestDelegate inner, PluginRequests pluginRequests, string template, string? displayName)
    {
        var stubEndpoint = new Endpoint(
            requestDelegate: null,
            new EndpointMetadataCollection(new RouteDiagnostics(template), new PluginEndpointMetadata(pluginRequests.PluginKey)),
            displayName);
        return context => InvokeAsync(context, inner, pluginRequests, stubEndpoint);
    }

    /// <summary>
    /// Runs one request in a new scope of the plug-in's container. While it runs,
    /// <see cref="HttpContext.RequestServices"/> resolves the plug-in's services first and the
    /// host's request services second; afterwards it is the host's again.
    /// </summary>
    /// <remarks>
    /// Afterwards the endpoint is replaced with <paramref name="stubEndpoint"/>, which holds no plug-in
    /// objects, only what logging and metrics read at the end of a request, and the form feature
    /// (which references the endpoint) is replaced. Servers reuse
    /// <see cref="HttpContext"/> objects for the next request on the same connection, and until then
    /// the endpoint would keep the plug-in in memory, even after it was unloaded.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task InvokeAsync(HttpContext httpContext, RequestDelegate inner, PluginRequests pluginRequests, Endpoint stubEndpoint)
    {
        if (!pluginRequests.InFlight.TryEnter())
        {
            // The endpoint was matched just before the plug-in's controllers were removed.
            httpContext.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        try
        {
            var hostServiceProvider = httpContext.RequestServices;
            var endpoint = httpContext.GetEndpoint();
            try
            {
                await using var asyncServiceScope = pluginRequests.Services.CreateAsyncScope();
                httpContext.RequestServices = new FallbackServiceProvider(asyncServiceScope.ServiceProvider, hostServiceProvider);
                await inner(httpContext);
            }
            finally
            {
                httpContext.RequestServices = hostServiceProvider;
                ReleaseEndpoint(httpContext, endpoint, stubEndpoint);
            }
        }
        finally
        {
            // Last and unconditional: a request that is never counted out makes every unload wait.
            pluginRequests.InFlight.Exit();
        }
    }

    private static void ReleaseEndpoint(HttpContext httpContext, Endpoint? endpoint, Endpoint stubEndpoint)
    {
        if (ReferenceEquals(httpContext.GetEndpoint(), endpoint))
        {
            httpContext.SetEndpoint(stubEndpoint);
        }

        // Routing and MVC create a form feature that holds the endpoint. Keep a form that was
        // read; otherwise the next access creates a new feature.
        if (httpContext.Features.Get<IFormFeature>() is FormFeature formFeature)
        {
            httpContext.Features.Set<IFormFeature>(formFeature.Form is { } readFormCollection ? new FormFeature(readFormCollection) : null);
        }
    }
}
