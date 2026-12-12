using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

/// <summary>Registers Splicer in a host's service collection.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="PluginHost"/> as a singleton. Host services that the options expose can
    /// be injected into plug-in services. Calling it again only applies <paramref name="configure"/>
    /// to the options already registered.
    /// </summary>
    /// <remarks>
    /// Exposed host singletons are created when the first plug-in that can use them is loaded, so a
    /// factory that throws makes that load fail. The container disposes singletons in reverse order of
    /// creation: one created after the <see cref="PluginHost"/> is disposed before the plug-ins are
    /// stopped. Dispose the <see cref="PluginHost"/> yourself before the container if plug-ins use such
    /// services in <see cref="IPlugin.OnStopping"/>; <c>EByte.Splicer.AspNetCore</c> does that when the
    /// application stops.
    /// </remarks>
    /// <param name="services">The host's service collection.</param>
    /// <param name="configure">Optional configuration of the <see cref="SplicerOptions"/>.</param>
    /// <returns>The service collection, for chaining.</returns>
    public static IServiceCollection AddSplicer(this IServiceCollection services, Action<SplicerOptions>? configure = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        if (services.LastOrDefault(d => d.ServiceType == typeof(SplicerOptions))?.ImplementationInstance is SplicerOptions existing)
        {
            configure?.Invoke(existing);
            return services;
        }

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
