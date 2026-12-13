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
    /// <param name="plugin">The plug-in.</param>
    /// <param name="template">The route template, kept for logging and metrics.</param>
    /// <param name="displayName">The endpoint's display name.</param>
    /// <returns>The wrapped request delegate.</returns>
    public static RequestDelegate Wrap(RequestDelegate inner, PluginRequests plugin, string template, string? displayName)
    {
        var stub = new Endpoint(
            requestDelegate: null,
            new EndpointMetadataCollection(new RouteDiagnostics(template), new PluginEndpointMetadata(plugin.PluginKey)),
            displayName);
        return context => InvokeAsync(context, inner, plugin, stub);
    }

    /// <summary>
    /// Runs one request in a new scope of the plug-in's container. While it runs,
    /// <see cref="HttpContext.RequestServices"/> resolves the plug-in's services first and the
    /// host's request services second; afterwards it is the host's again.
    /// </summary>
    /// <remarks>
    /// Afterwards the endpoint is replaced with <paramref name="stub"/>, which holds no plug-in
    /// objects, only what logging and metrics read at the end of a request, and the form feature
    /// (which references the endpoint) is replaced. Servers reuse
    /// <see cref="HttpContext"/> objects for the next request on the same connection, and until then
    /// the endpoint would keep the plug-in in memory, even after it was unloaded.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task InvokeAsync(HttpContext context, RequestDelegate inner, PluginRequests plugin, Endpoint stub)
    {
        if (!plugin.InFlight.TryEnter())
        {
            // The endpoint was matched just before the plug-in's controllers were removed.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        try
        {
            var hostServices = context.RequestServices;
            var endpoint = context.GetEndpoint();
            try
            {
                await using var scope = plugin.Services.CreateAsyncScope();
                context.RequestServices = new FallbackServiceProvider(scope.ServiceProvider, hostServices);
                await inner(context);
            }
            finally
            {
                context.RequestServices = hostServices;
                ReleaseEndpoint(context, endpoint, stub);
            }
        }
        finally
        {
            // Last and unconditional: a request that is never counted out makes every unload wait.
            plugin.InFlight.Exit();
        }
    }

    private static void ReleaseEndpoint(HttpContext context, Endpoint? endpoint, Endpoint stub)
    {
        if (ReferenceEquals(context.GetEndpoint(), endpoint))
        {
            context.SetEndpoint(stub);
        }

        // Routing and MVC create a form feature that holds the endpoint. Keep a form that was
        // read; otherwise the next access creates a new feature.
        if (context.Features.Get<IFormFeature>() is FormFeature form)
        {
            context.Features.Set<IFormFeature>(form.Form is { } read ? new FormFeature(read) : null);
        }
    }
}
