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
/// <para>
/// ASP.NET Core's own services, and options of ASP.NET Core types such as <c>IOptions&lt;JsonOptions&gt;</c>,
/// come from the host first: a plug-in that calls <c>AddOptions</c> would otherwise hide the
/// application's settings with defaults. <c>IServiceScopeFactory</c> stays the plug-in's, so that
/// scopes created during the request can resolve the plug-in's services.
/// </para>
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

        return Resolve(serviceType, () => plugin.GetService(serviceType), () => host.GetService(serviceType));
    }

    /// <inheritdoc />
    public object? GetKeyedService(Type serviceType, object? serviceKey)
        => Resolve(
            serviceType,
            () => (plugin as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey),
            () => (host as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey));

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

    private static object? Resolve(Type serviceType, Func<object?> fromPlugin, Func<object?> fromHost)
    {
        if (CollectibleTypes.Involves(serviceType))
        {
            return TryPlugin(fromPlugin);
        }

        Func<object?> pluginFirst = () => TryPlugin(fromPlugin);
        var hostFirst = IsFrameworkService(serviceType);
        var service = hostFirst ? fromHost() : pluginFirst();
        return service is null || IsEmptySequence(service)
            ? (hostFirst ? pluginFirst() : fromHost()) ?? service
            : service;
    }

    /// <summary>True for ASP.NET Core services and for options or sequences of ASP.NET Core types.</summary>
    private static bool IsFrameworkService(Type serviceType)
    {
        if (serviceType == typeof(IServiceScopeFactory))
        {
            return false;
        }

        if (serviceType.IsConstructedGenericType
            && (serviceType.GetGenericTypeDefinition() == typeof(IEnumerable<>)
                || serviceType.GetGenericTypeDefinition().Namespace == "Microsoft.Extensions.Options"))
        {
            return serviceType.GenericTypeArguments.All(IsFrameworkService);
        }

        return serviceType.Assembly.GetName().Name?.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal) == true;
    }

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
