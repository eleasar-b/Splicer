using Microsoft.Extensions.DependencyInjection;

namespace Splicer.AspNetCore;

/// <summary>
/// Resolves services from a scope of a plug-in's provider first and from the host's request services
/// second. It is <c>HttpContext.RequestServices</c> while a plug-in controller handles a request.
/// </summary>
/// <remarks>
/// Service types that involve a plug-in type, such as <c>ILogger&lt;TodoEndpoints&gt;</c>, are never
/// resolved from the host: the host's container would cache them and keep the plug-in in memory.
/// The plug-in's container builds them instead if the host exposes the open generic (see
/// <c>SplicerOptions.ExposeHostService</c>).
/// </remarks>
/// <param name="plugin">The request's scope of the plug-in's provider.</param>
/// <param name="host">The host's request services.</param>
internal sealed class FallbackServiceProvider(IServiceProvider plugin, IServiceProvider host)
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

        var service = TryPlugin(() => plugin.GetService(serviceType));
        return (service is null || IsEmptySequence(service)) && !CollectibleTypes.Involves(serviceType)
            ? host.GetService(serviceType) ?? service
            : service;
    }

    /// <inheritdoc />
    public object? GetKeyedService(Type serviceType, object? serviceKey)
    {
        var service = TryPlugin(() => (plugin as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey));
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
           || (TryPlugin(() => plugin.GetService(typeof(IServiceProviderIsService))) as IServiceProviderIsService)?.IsService(serviceType) == true
           || (!CollectibleTypes.Involves(serviceType)
               && (host.GetService(typeof(IServiceProviderIsService)) as IServiceProviderIsService)?.IsService(serviceType) == true);

    /// <inheritdoc />
    public bool IsKeyedService(Type serviceType, object? serviceKey)
        => (TryPlugin(() => plugin.GetService(typeof(IServiceProviderIsKeyedService))) as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true
           || (!CollectibleTypes.Involves(serviceType)
               && (host.GetService(typeof(IServiceProviderIsKeyedService)) as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true);

    /// <summary>
    /// Resolves from the plug-in. If the plug-in was unloaded while the request was still running
    /// (the drain timed out), its container is disposed; then only the host's services are left.
    /// </summary>
    private static object? TryPlugin(Func<object?> resolve)
    {
        try
        {
            return resolve();
        }
        catch (ObjectDisposedException)
        {
            return null;
        }
    }

    /// <summary>Microsoft DI resolves <c>IEnumerable&lt;T&gt;</c> without registrations to an empty array.</summary>
    private static bool IsEmptySequence(object service) => service is Array { Length: 0 };
}
