using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Splicer.AspNetCore;

/// <summary>Builds a plug-in's endpoints and wraps them so that each request runs in the plug-in's container.</summary>
internal static class PluginEndpointFactory
{
    /// <summary>Lets the plug-in's <see cref="IEndpointModule"/>s map their endpoints.</summary>
    /// <param name="pluginId">The plug-in id.</param>
    /// <param name="pluginServices">The plug-in's own service provider.</param>
    /// <param name="hostServices">The application's service provider.</param>
    /// <param name="hostRoutes">The application's route builder.</param>
    /// <param name="conventions">The conventions for all plug-in endpoints.</param>
    /// <returns>The plug-in's endpoints, or null if it has no <see cref="IEndpointModule"/>.</returns>
    // NoInlining: the modules are plug-in objects and must not end up in a caller's stack frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static PluginEndpointSet? Create(
        string pluginId,
        IServiceProvider pluginServices,
        IServiceProvider hostServices,
        IEndpointRouteBuilder hostRoutes,
        PluginEndpointConventions conventions)
    {
        var modules = pluginServices.GetServices<IEndpointModule>().ToList();
        if (modules.Count == 0)
        {
            return null;
        }

        var set = new PluginEndpointSet(pluginId, pluginServices, PluginJsonOptions.Create(hostServices));
        var routes = new PluginRouteBuilder(new FallbackServiceProvider(pluginServices, hostServices, set.Json), hostRoutes);
        var group = routes.MapGroup(string.Empty).WithMetadata(new PluginEndpointMetadata(pluginId));
        conventions.ApplyTo(group);
        foreach (var module in modules)
        {
            module.MapEndpoints(group);
        }

        set.Endpoints = routes.DataSources.SelectMany(source => source.Endpoints).Select(e => Track(e, set)).ToList();
        return set;
    }

    /// <summary>Wraps an endpoint's request delegate with request counting and the plug-in's request scope.</summary>
    private static RouteEndpoint Track(Endpoint endpoint, PluginEndpointSet set)
    {
        if (endpoint is not RouteEndpoint { RequestDelegate: { } inner } route)
        {
            throw new PluginException(
                $"Plug-in '{set.PluginId}' mapped '{endpoint.DisplayName}', which is not a route endpoint with a request delegate. Only route endpoints are supported.");
        }

        var stub = Stub(route, set.PluginId);
        return new RouteEndpoint(context => InvokeAsync(context, inner, set, stub), route.RoutePattern, route.Order, route.Metadata, route.DisplayName);
    }

    /// <summary>
    /// Creates the endpoint that stands in for a plug-in endpoint after its request delegate has
    /// finished. It holds no plug-in objects, only what logging and metrics read at the end of a
    /// request: the route template and the plug-in id.
    /// </summary>
    private static Endpoint Stub(RouteEndpoint route, string pluginId)
    {
        var template = route.Metadata.GetMetadata<IRouteDiagnosticsMetadata>()?.Route ?? route.RoutePattern.RawText ?? string.Empty;
        return new Endpoint(requestDelegate: null, new EndpointMetadataCollection(new RouteDiagnostics(template), new PluginEndpointMetadata(pluginId)), route.DisplayName);
    }

    /// <summary>
    /// Runs one request in a new scope of the plug-in's container. While it runs,
    /// <see cref="HttpContext.RequestServices"/> resolves the plug-in's services first and the
    /// host's request services second; afterwards it is the host's again.
    /// </summary>
    /// <remarks>
    /// Afterwards the endpoint is replaced with <paramref name="stub"/>. Servers reuse
    /// <see cref="HttpContext"/> objects for the next request on the same connection, and until then
    /// the endpoint would keep the plug-in in memory, even after it was unloaded.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task InvokeAsync(HttpContext context, RequestDelegate inner, PluginEndpointSet set, Endpoint stub)
    {
        if (!set.Requests.TryEnter())
        {
            // The endpoint was matched just before the plug-in's endpoints were removed.
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }

        var hostServices = context.RequestServices;
        try
        {
            await using var scope = set.Services.CreateAsyncScope();
            context.RequestServices = new FallbackServiceProvider(scope.ServiceProvider, hostServices, set.Json);
            await inner(context);
        }
        finally
        {
            context.RequestServices = hostServices;
            if (context.GetEndpoint() is RouteEndpoint { RequestDelegate: not null } current && current.Metadata.GetMetadata<PluginEndpointMetadata>() is not null)
            {
                context.SetEndpoint(stub);
            }

            set.Requests.Exit();
        }
    }
}
