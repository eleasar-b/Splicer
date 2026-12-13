using EByte.Splicer.AspNetCore.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace EByte.Splicer.AspNetCore;

/// <summary>Registers the ASP.NET Core integration of Splicer.</summary>
public static class PluginControllerServiceCollectionExtensions
{
    /// <summary>
    /// Lets plug-ins add MVC controllers to the application. Call it after <c>AddSplicer</c>, and map
    /// the controllers with <see cref="PluginControllerEndpointRouteBuilderExtensions.MapPluginControllers"/>.
    /// Adds the MVC controller services (<c>AddControllers</c>) if the application has not done so,
    /// and exposes <see cref="ILoggerFactory"/> and <see cref="ILogger{TCategoryName}"/> to plug-ins.
    /// The routes of each plug-in's controllers are put below <see cref="PluginControllerOptions.RoutePrefix"/>.
    /// All plug-ins are unloaded when the application stops, while the host's services still work.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configure">Optional configuration of the <see cref="PluginControllerOptions"/>.</param>
    /// <returns>The service collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException"><c>AddSplicer</c> has not been called.</exception>
    public static IServiceCollection AddPluginControllers(this IServiceCollection services, Action<PluginControllerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var splicerOptions = services.LastOrDefault(d => d.ServiceType == typeof(SplicerOptions))?.ImplementationInstance as SplicerOptions
            ?? throw new InvalidOperationException("Call AddSplicer before AddPluginControllers.");

        // ILogger<T> of plug-in types must be built in the plug-in's container, not cached in the host's.
        splicerOptions.ExposeHostService<ILoggerFactory>().ExposeHostService(typeof(ILogger<>));

        if (!services.Any(d => d.ServiceType == typeof(ApplicationPartManager)))
        {
            services.AddControllers();
        }

        var pluginControllerOptions = new PluginControllerOptions();
        configure?.Invoke(pluginControllerOptions);
        services.TryAddSingleton<PluginActionDescriptorChangeProvider>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IActionDescriptorChangeProvider, PluginActionDescriptorChangeProvider>(
            sp => sp.GetRequiredService<PluginActionDescriptorChangeProvider>()));
        services.TryAddSingleton(sp => new PluginControllerManager(
            sp.GetRequiredService<PluginHost>(),
            sp,
            sp.GetRequiredService<ApplicationPartManager>(),
            sp.GetRequiredService<PluginActionDescriptorChangeProvider>(),
            pluginControllerOptions,
            sp.GetService<ILoggerFactory>()?.CreateLogger("EByte.Splicer.AspNetCore") ?? NullLogger.Instance));
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IHostedService, PluginHostShutdown>());

        // The manager is looked up when MVC applies the convention, not while MvcOptions is built.
        services.AddOptions<MvcOptions>().Configure<IServiceProvider>((mvc, sp) => mvc.Conventions.Add(
            new PluginRoutePrefixConvention(pluginControllerOptions.RoutePrefix, a => sp.GetRequiredService<PluginControllerManager>().FindKey(a))));
        return services;
    }
}
