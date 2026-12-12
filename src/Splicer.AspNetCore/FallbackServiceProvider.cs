using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Splicer.AspNetCore;

/// <summary>
/// Resolves services from a plug-in's provider first and from the host's provider second. Used while
/// a plug-in's endpoints are built (with the root providers) and for each request (with a scope of
/// the plug-in's provider and the host's request services).
/// </summary>
/// <remarks>
/// Service types that involve a plug-in type, such as <c>ILogger&lt;TodoEndpoints&gt;</c>, are never
/// resolved from the host: the host's container would cache them and keep the plug-in in memory.
/// The plug-in's container builds them instead if the host exposes the open generic (see
/// <c>SplicerOptions.ExposeHostService</c>). For the same reason the Minimal API JSON options are
/// the plug-in's own copy (see <see cref="PluginJsonOptions"/>).
/// </remarks>
/// <param name="plugin">The plug-in's provider or scope.</param>
/// <param name="host">The host's provider or request services.</param>
/// <param name="json">The plug-in's JSON options.</param>
internal sealed class FallbackServiceProvider(IServiceProvider plugin, IServiceProvider host, IOptions<JsonOptions> json)
    : IKeyedServiceProvider, IServiceProviderIsKeyedService
{
    /// <inheritdoc />
    public object? GetService(Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);
        if (serviceType == typeof(IServiceProvider)
            || serviceType == typeof(IKeyedServiceProvider)
            || serviceType == typeof(IServiceProviderIsService)
            || serviceType == typeof(IServiceProviderIsKeyedService))
        {
            return this;
        }

        if (serviceType == typeof(IOptions<JsonOptions>))
        {
            return json;
        }

        var service = plugin.GetService(serviceType);
        return (service is null || IsEmptySequence(service)) && !CollectibleTypes.Involves(serviceType)
            ? host.GetService(serviceType) ?? service
            : service;
    }

    /// <inheritdoc />
    public object? GetKeyedService(Type serviceType, object? serviceKey)
    {
        var service = (plugin as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey);
        return (service is null || IsEmptySequence(service)) && !CollectibleTypes.Involves(serviceType)
            ? (host as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey) ?? service
            : service;
    }

    /// <inheritdoc />
    public object GetRequiredKeyedService(Type serviceType, object? serviceKey)
        => GetKeyedService(serviceType, serviceKey)
           ?? throw new InvalidOperationException($"No service for type '{serviceType}' with key '{serviceKey}' has been registered.");

    /// <inheritdoc />
    public bool IsService(Type serviceType)
        => serviceType == typeof(IServiceProvider)
           || (plugin.GetService(typeof(IServiceProviderIsService)) as IServiceProviderIsService)?.IsService(serviceType) == true
           || (!CollectibleTypes.Involves(serviceType)
               && (host.GetService(typeof(IServiceProviderIsService)) as IServiceProviderIsService)?.IsService(serviceType) == true);

    /// <inheritdoc />
    public bool IsKeyedService(Type serviceType, object? serviceKey)
        => (plugin.GetService(typeof(IServiceProviderIsKeyedService)) as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true
           || (!CollectibleTypes.Involves(serviceType)
               && (host.GetService(typeof(IServiceProviderIsKeyedService)) as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true);

    /// <summary>Microsoft DI resolves <c>IEnumerable&lt;T&gt;</c> without registrations to an empty array.</summary>
    private static bool IsEmptySequence(object service) => service is Array { Length: 0 };
}
