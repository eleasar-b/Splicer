using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace Splicer.AspNetCore;

/// <summary>Adds the endpoints of plug-ins to an ASP.NET Core application.</summary>
public static class PluginEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Adds the endpoints of all loaded plug-ins and keeps them up to date: endpoints of plug-ins
    /// loaded later appear right away, and the endpoints of a plug-in that is being unloaded disappear
    /// before it is unloaded. Plug-ins can be loaded before or after this call.
    /// </summary>
    /// <param name="endpoints">The application's endpoint route builder, usually the <c>WebApplication</c>.</param>
    /// <returns>
    /// A builder for conventions that apply to all plug-in endpoints, such as
    /// <c>RequireAuthorization()</c> or <c>AddEndpointFilter(...)</c>. They apply to plug-ins loaded
    /// after the convention was added, so add them before loading plug-ins.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="PluginEndpointServiceCollectionExtensions.AddPluginEndpoints"/> has not been called,
    /// or the plug-in endpoints have already been mapped.
    /// </exception>
    public static IEndpointConventionBuilder MapPluginEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var source = endpoints.ServiceProvider.GetService<PluginEndpointDataSource>()
            ?? throw new InvalidOperationException("Call services.AddPluginEndpoints() before MapPluginEndpoints().");

        endpoints.DataSources.Add(source);
        source.Attach(endpoints);
        return source.Conventions;
    }
}
