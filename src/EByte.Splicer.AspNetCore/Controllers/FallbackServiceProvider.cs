using System.Collections.Concurrent;
using EByte.Splicer.AspNetCore.Caches;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace EByte.Splicer.AspNetCore.Controllers;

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
/// Options of ASP.NET Core types, such as <c>IOptions&lt;JsonOptions&gt;</c>, come from the host first
/// unless the plug-in configures them itself: a plug-in that calls <c>AddOptions</c> would otherwise
/// hide the application's settings with defaults. Everything else the plug-in registered itself
/// wins, ASP.NET Core services included (for example its own authorization handlers).
/// </para>
/// </remarks>
/// <param name="pluginServiceProvider">The request's scope of the plug-in's provider.</param>
/// <param name="hostServiceProvider">The host's request services.</param>
internal sealed class FallbackServiceProvider(IServiceProvider pluginServiceProvider, IServiceProvider hostServiceProvider)
    : IKeyedServiceProvider, IServiceProviderIsKeyedService
{
    // Only types without plug-in types get here (see Resolve), so the cache cannot keep a plug-in alive.
    private static readonly ConcurrentDictionary<Type, Type?> _aspNetCoreOptions = new();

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

        return Resolve(serviceType, () => pluginServiceProvider.GetService(serviceType), () => hostServiceProvider.GetService(serviceType));
    }

    /// <inheritdoc />
    public object? GetKeyedService(Type serviceType, object? serviceKey)
    {
        return Resolve(
            serviceType,
            () => (pluginServiceProvider as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey),
            () => (hostServiceProvider as IKeyedServiceProvider)?.GetKeyedService(serviceType, serviceKey));
    }

    /// <inheritdoc />
    public object GetRequiredKeyedService(Type serviceType, object? serviceKey)
    {
        return GetKeyedService(serviceType, serviceKey)
               ?? throw new InvalidOperationException($"No service for type '{serviceType}' with key '{serviceKey}' has been registered.");
    }

    /// <inheritdoc />
    public bool IsService(Type serviceType)
    {
        return serviceType == typeof(IServiceProvider)
               || (TryPlugin(() => pluginServiceProvider.GetService(typeof(IServiceProviderIsService))) as IServiceProviderIsService)?.IsService(serviceType) == true
               || (!CollectibleTypes.Involves(serviceType)
                   && (hostServiceProvider.GetService(typeof(IServiceProviderIsService)) as IServiceProviderIsService)?.IsService(serviceType) == true);
    }

    /// <inheritdoc />
    public bool IsKeyedService(Type serviceType, object? serviceKey)
    {
        return (TryPlugin(() => pluginServiceProvider.GetService(typeof(IServiceProviderIsKeyedService))) as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true
               || (!CollectibleTypes.Involves(serviceType)
                   && (hostServiceProvider.GetService(typeof(IServiceProviderIsKeyedService)) as IServiceProviderIsKeyedService)?.IsKeyedService(serviceType, serviceKey) == true);
    }

    private object? Resolve(Type serviceType, Func<object?> fromPlugin, Func<object?> fromHost)
    {
        if (CollectibleTypes.Involves(serviceType))
        {
            return TryPlugin(fromPlugin);
        }

        Func<object?> pluginFirst = () => TryPlugin(fromPlugin);
        var hostFirst = _aspNetCoreOptions.GetOrAdd(serviceType, AspNetCoreOptionsType) is { } optionsType && !PluginConfigures(optionsType);
        var service = hostFirst ? fromHost() : pluginFirst();
        return service is null || IsEmptySequence(service)
            ? (hostFirst ? pluginFirst() : fromHost()) ?? service
            : service;
    }

    /// <summary>Returns <c>T</c> for an options service such as <c>IOptions&lt;T&gt;</c> of an ASP.NET Core type, otherwise null.</summary>
    private static Type? AspNetCoreOptionsType(Type serviceType)
    {
        return serviceType.IsConstructedGenericType
               && serviceType.GetGenericTypeDefinition().Namespace == "Microsoft.Extensions.Options"
               && serviceType.GenericTypeArguments is [var optionsType]
               && optionsType.Assembly.GetName().Name?.StartsWith("Microsoft.AspNetCore.", StringComparison.Ordinal) == true
                ? optionsType
                : null;
    }

    private bool PluginConfigures(Type optionsType)
    {
        return TryPlugin(() => pluginServiceProvider.GetService(typeof(IServiceProviderIsService))) is IServiceProviderIsService serviceProviderIsService
               && (serviceProviderIsService.IsService(typeof(IConfigureOptions<>).MakeGenericType(optionsType))
                   || serviceProviderIsService.IsService(typeof(IPostConfigureOptions<>).MakeGenericType(optionsType)));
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
    private static bool IsEmptySequence(object service)
    {
        return service is Array { Length: 0 };
    }
}
