using EByte.Splicer.AspNetCore.Controllers;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.AspNetCore;

/// <summary>Adds the controllers of plug-ins to an ASP.NET Core application.</summary>
public static class PluginControllerEndpointRouteBuilderExtensions
{
    /// <summary>
    /// Maps the application's controllers (like <c>MapControllers</c>) and keeps the plug-ins'
    /// controllers up to date: controllers of plug-ins loaded later appear right away, and the
    /// controllers of a plug-in that is being unloaded disappear before it is unloaded. Plug-ins can
    /// be loaded before or after this call.
    /// </summary>
    /// <param name="endpoints">The application's endpoint route builder, usually the <c>WebApplication</c>.</param>
    /// <returns>
    /// A builder for conventions that apply to all plug-in controllers (not to the application's own),
    /// such as <c>RequireAuthorization()</c>.
    /// </returns>
    /// <exception cref="InvalidOperationException">
    /// <see cref="PluginControllerServiceCollectionExtensions.AddPluginControllers"/> has not been called,
    /// or the plug-in controllers have already been mapped.
    /// </exception>
    public static IEndpointConventionBuilder MapPluginControllers(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);
        var pluginControllerManager = endpoints.ServiceProvider.GetService<PluginControllerManager>()
            ?? throw new InvalidOperationException("Call services.AddPluginControllers() before MapPluginControllers().");

        pluginControllerManager.Attach(endpoints);
        return pluginControllerManager.Conventions;
    }
}
