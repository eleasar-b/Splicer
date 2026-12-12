using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

/// <summary>Registers Splicer in a host's service collection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="PluginHost"/> as a singleton. Host services that the options expose can
    /// be injected into plug-in services.
    /// </summary>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configure">Optional configuration of the <see cref="SplicerOptions"/>.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddSplicer(this IServiceCollection services, Action<SplicerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        var options = new SplicerOptions();
        configure?.Invoke(options);

        // The options are registered so that integrations such as EByte.Splicer.AspNetCore can add
        // shared assemblies before the host is created. The collection is captured, not copied, so
        // registrations added after AddSplicer are included.
        services.AddSingleton(options);
        services.AddSingleton(sp => new PluginHost(options, sp, services));
        return services;
    }
}
