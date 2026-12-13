using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer;

/// <summary>Registers Splicer in a host's service collection.</summary>
public static class ServiceCollectionExtensions
{
    [ThreadStatic]
    private static bool t_creatingHost;

    /// <summary>
    /// Registers <see cref="PluginHost"/> as a singleton. Host services that the options expose can
    /// be injected into plug-in services. Calling it again only applies <paramref name="configure"/>
    /// to the options already registered.
    /// </summary>
    /// <remarks>
    /// Exposed host singletons are created together with the <see cref="PluginHost"/>. The container
    /// disposes singletons in reverse order of creation, so they are still usable while the host stops
    /// the plug-ins on dispose. A singleton that cannot be created then, for example because it depends
    /// on the <see cref="PluginHost"/> itself, is created when the first plug-in that uses it is loaded;
    /// it is disposed before the plug-ins are stopped. Dispose the <see cref="PluginHost"/> yourself
    /// before the container if plug-ins use such a service in <see cref="IPlugin.OnStopping"/>.
    /// </remarks>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configure">Optional configuration of the <see cref="SplicerOptions"/>.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddSplicer(this IServiceCollection services, Action<SplicerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.Any(d => d.ServiceType == typeof(PluginHost))
            && services.LastOrDefault(d => d.ServiceType == typeof(SplicerOptions))?.ImplementationInstance is SplicerOptions existingSplicerOptions)
        {
            configure?.Invoke(existingSplicerOptions);
            return services;
        }

        var splicerOptions = new SplicerOptions();
        configure?.Invoke(splicerOptions);

        // The options are registered so that integrations such as EByte.Splicer.AspNetCore can add
        // shared assemblies before the host is created. The collection is captured, not copied, so
        // registrations added after AddSplicer are included.
        services.AddSingleton(splicerOptions);
        services.AddSingleton(sp =>
        {
            // The host resolves the exposed singletons while it is created; one of them that needs
            // the host would make the container call this factory again.
            if (t_creatingHost)
            {
                throw new InvalidOperationException("The PluginHost is being created; a service it resolves depends on it.");
            }

            t_creatingHost = true;
            try
            {
                return new PluginHost(splicerOptions, sp, services);
            }
            finally
            {
                t_creatingHost = false;
            }
        });
        return services;
    }
}
