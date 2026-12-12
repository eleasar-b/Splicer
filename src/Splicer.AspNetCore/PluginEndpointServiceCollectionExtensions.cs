using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Splicer.AspNetCore;

/// <summary>Registers the ASP.NET Core integration of Splicer.</summary>
public static class PluginEndpointServiceCollectionExtensions
{
    /// <summary>
    /// Lets plug-ins add endpoints through <see cref="IEndpointModule"/>. Call it after <c>AddSplicer</c>,
    /// and map the endpoints with <see cref="PluginEndpointRouteBuilderExtensions.MapPluginEndpoints"/>.
    /// Also exposes <see cref="ILoggerFactory"/> and <see cref="ILogger{TCategoryName}"/> to plug-ins.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configure">Optional configuration of the <see cref="PluginEndpointOptions"/>.</param>
    /// <returns>The service collection, for chaining.</returns>
    /// <exception cref="InvalidOperationException"><c>AddSplicer</c> has not been called.</exception>
    public static IServiceCollection AddPluginEndpoints(this IServiceCollection services, Action<PluginEndpointOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var splicer = services.LastOrDefault(d => d.ServiceType == typeof(SplicerOptions))?.ImplementationInstance as SplicerOptions
            ?? throw new InvalidOperationException("Call AddSplicer before AddPluginEndpoints.");

        // Plug-ins must see the host's IEndpointModule, not a copy of their own. Logging is exposed so
        // that ILogger<T> of plug-in types is built in the plug-in's container, not cached in the host's.
        splicer.SharedAssemblies.Add(typeof(IEndpointModule).Assembly.GetName().Name!);
        splicer.ExposeHostService<ILoggerFactory>().ExposeHostService(typeof(ILogger<>));

        var options = new PluginEndpointOptions();
        configure?.Invoke(options);
        services.TryAddSingleton(sp => new PluginEndpointDataSource(
            sp.GetRequiredService<PluginHost>(),
            sp,
            options,
            sp.GetService<ILoggerFactory>()?.CreateLogger("Splicer.AspNetCore") ?? NullLogger.Instance));
        return services;
    }
}
