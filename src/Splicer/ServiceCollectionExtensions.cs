using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="PluginHost"/> as a singleton. Every host service registered in this
    /// collection (singleton or transient, closed types) can be injected into plug-in services.
    /// </summary>
    public static IServiceCollection AddSplicer(this IServiceCollection services, Action<SplicerOptions>? configure = null)
    {
        var options = new SplicerOptions();
        configure?.Invoke(options);
        // The collection is captured, not copied, so registrations added after AddSplicer are included.
        services.AddSingleton(sp => new PluginHost(options, sp, services));
        return services;
    }
}
