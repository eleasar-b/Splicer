using System.Reflection;
using System.Runtime.CompilerServices;
using EByte.Splicer.AspNetCore.Caches;
using EByte.Splicer.AspNetCore.Requests;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EByte.Splicer.AspNetCore.Controllers;

/// <summary>
/// Follows the plug-in host and adds each plug-in's MVC controllers to the application while the
/// plug-in is loaded. Its main assembly becomes an <see cref="AssemblyPart"/>, and a convention on the
/// MVC endpoints runs each request to a plug-in controller in the plug-in's container. Before a
/// plug-in is unloaded, its controllers are removed, its in-flight requests are drained and its types
/// are removed from framework caches.
/// </summary>
internal sealed partial class PluginControllerManager : IDisposable
{
    private readonly Lock _gateLock = new(); // guards _plugins; Apply takes it inside MVC's rebuild
    private readonly Lock _partsGateLock = new(); // serializes changes to the parts with MVC's rebuild
    private readonly Dictionary<Assembly, PluginRequests> _plugins = [];
    private readonly PluginHost _pluginHost;
    private readonly ApplicationPartManager _applicationPartManager;
    private readonly PluginActionDescriptorChangeProvider _pluginActionDescriptorChangeProvider;
    private readonly PluginControllerOptions _pluginControllerOptions;
    private readonly ILogger _logger;
    private readonly PluginCacheCleanup _pluginCacheCleanup;
    private bool _attached;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="pluginHost">The plug-in host to follow.</param>
    /// <param name="hostServiceProvider">The application's service provider.</param>
    /// <param name="applicationPartManager">MVC's application parts.</param>
    /// <param name="pluginActionDescriptorChangeProvider">Tells MVC to rebuild its actions.</param>
    /// <param name="pluginControllerOptions">The options.</param>
    /// <param name="logger">Receives errors and drain timeouts.</param>
    public PluginControllerManager(
        PluginHost pluginHost,
        IServiceProvider hostServiceProvider,
        ApplicationPartManager applicationPartManager,
        PluginActionDescriptorChangeProvider pluginActionDescriptorChangeProvider,
        PluginControllerOptions pluginControllerOptions,
        ILogger logger)
    {
        _pluginHost = pluginHost;
        _applicationPartManager = applicationPartManager;
        _pluginActionDescriptorChangeProvider = pluginActionDescriptorChangeProvider;
        _pluginControllerOptions = pluginControllerOptions;
        _logger = logger;
        _pluginCacheCleanup = new PluginCacheCleanup(hostServiceProvider, logger);
    }

    /// <summary>Gets the conventions for all plug-in controllers.</summary>
    public PluginEndpointConventions Conventions { get; } = new();

    /// <summary>
    /// Maps the application's controllers with the plug-in convention, starts following the plug-in
    /// host and adds the plug-ins that are already loaded.
    /// </summary>
    /// <param name="endpoints">The application's route builder.</param>
    /// <exception cref="InvalidOperationException">Already attached.</exception>
    public void Attach(IEndpointRouteBuilder endpoints)
    {
        lock (_gateLock)
        {
            if (_attached)
            {
                throw new InvalidOperationException("MapPluginControllers() can only be called once.");
            }

            _attached = true;
        }

        _pluginCacheCleanup.WarnAboutMissingTargets();

        // MVC reads the application parts lazily on request threads, without a lock. Building the
        // actions now means that later changes are only read by the rebuild that NotifyChanged runs
        // on this side. Other readers of the parts (ApiExplorer, view components) are not synchronized.
        _ = endpoints.ServiceProvider.GetService<IActionDescriptorCollectionProvider>()?.ActionDescriptors;

        // MapControllers is idempotent: it reuses the application's controller data source.
        var controllerActionEndpointConventionBuilder = endpoints.MapControllers();
        controllerActionEndpointConventionBuilder.Add(Apply);
        controllerActionEndpointConventionBuilder.Finally(ApplyFinally);
        _pluginHost.PluginLoaded += OnPluginLoaded;
        _pluginHost.PluginUnloading += OnPluginUnloading;
        foreach (var pluginDescriptor in _pluginHost.Plugins)
        {
            Add(pluginDescriptor.Key);
        }
    }

    /// <summary>Gets the key of the plug-in whose controllers an assembly contains.</summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The plug-in key, or null if the assembly is not a plug-in with controllers.</returns>
    public string? FindKey(Assembly assembly)
    {
        lock (_gateLock)
        {
            return _plugins.TryGetValue(assembly, out var pluginRequests) ? pluginRequests.PluginKey : null;
        }
    }

    /// <summary>Stops following the plug-in host.</summary>
    public void Dispose()
    {
        _pluginHost.PluginLoaded -= OnPluginLoaded;
        _pluginHost.PluginUnloading -= OnPluginUnloading;
        _pluginCacheCleanup.Dispose();
    }

    /// <summary>Checks whether an assembly contains controllers, the way MVC finds them.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasControllers(Assembly assembly)
    {
        var applicationPartManager = new ApplicationPartManager();
        applicationPartManager.ApplicationParts.Add(new AssemblyPart(assembly));
        applicationPartManager.FeatureProviders.Add(new ControllerFeatureProvider());
        var controllerFeature = new ControllerFeature();
        applicationPartManager.PopulateFeature(controllerFeature);
        return controllerFeature.Controllers.Count > 0;
    }

    private void OnPluginLoaded(object? sender, PluginEventArgs e)
    {
        Add(e.Plugin.Key);
    }

    private void OnPluginUnloading(object? sender, PluginEventArgs e)
    {
        Remove(e.Plugin.Key);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Add(string pluginKey)
    {
        Assembly? addedAssembly = null;
        try
        {
            var serviceProvider = _pluginHost.GetPluginServices(pluginKey);
            if (serviceProvider.GetService<PluginInfo>()?.Assembly is not { } assembly || !HasControllers(assembly))
            {
                return;
            }

            lock (_partsGateLock)
            {
                lock (_gateLock)
                {
                    if (!_plugins.TryAdd(assembly, new PluginRequests(pluginKey, serviceProvider)))
                    {
                        return;
                    }
                }

                addedAssembly = assembly;
                _applicationPartManager.ApplicationParts.Add(new AssemblyPart(assembly));
                _pluginActionDescriptorChangeProvider.NotifyChanged();
            }

            // Attach adds the plug-ins it found outside the host's lock; one of them may have been
            // unloaded in the meantime, before its entry existed. The host's lock orders this check
            // after such an unload.
            if (!_pluginHost.IsLoaded(pluginKey) || !ReferenceEquals(_pluginHost.GetPluginServices(pluginKey), serviceProvider))
            {
                Remove(pluginKey);
            }
        }
        catch (Exception ex)
        {
            // The plug-in stays loaded; failing here would break loading the plug-ins after it.
            if (addedAssembly is not null)
            {
                Detach(addedAssembly);
            }

            // A plug-in that was unloaded while it was added is no error.
            if (_pluginHost.IsLoaded(pluginKey))
            {
                LogAddFailed(_logger, ex, pluginKey);
            }
        }
    }

    /// <summary>
    /// Removes a plug-in's controllers, drains its requests and cleans the caches. Runs inside the
    /// host's unload, so nothing here may throw: each step logs its own failure.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Remove(string pluginKey)
    {
        Assembly? assembly;
        lock (_gateLock)
        {
            assembly = _plugins.FirstOrDefault(p => p.Value.PluginKey == pluginKey).Key;
        }

        if (assembly is null || Detach(assembly) is not { } pluginRequests)
        {
            return;
        }

        var drained = pluginRequests.InFlight.Drain(_pluginControllerOptions.DrainTimeout);
        _pluginCacheCleanup.AfterUnload(pluginKey, pluginRequests.InFlight, drained, _pluginControllerOptions.DrainTimeout);
    }

    /// <summary>
    /// Removes a plug-in's entry and application part. MVC rebuilds its actions and endpoints right
    /// away; new requests to the plug-in get 404.
    /// </summary>
    /// <returns>The removed entry, or null if there was none.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private PluginRequests? Detach(Assembly assembly)
    {
        lock (_partsGateLock)
        {
            lock (_gateLock)
            {
                if (!_plugins.ContainsKey(assembly))
                {
                    return null;
                }
            }

            // The part goes first: if MVC rebuilds in between (dotnet watch), the controllers must not
            // be mapped again without the entry that counts their requests for the drain
            foreach (var assemblyPart in _applicationPartManager.ApplicationParts.OfType<AssemblyPart>().Where(p => p.Assembly == assembly).ToList())
            {
                _applicationPartManager.ApplicationParts.Remove(assemblyPart);
            }

            PluginRequests? pluginRequests;
            lock (_gateLock)
            {
                _plugins.Remove(assembly, out pluginRequests);
            }

            _pluginCacheCleanup.Step("NotifyChanged", _pluginActionDescriptorChangeProvider.NotifyChanged);
            return pluginRequests;
        }
    }

    /// <summary>The convention on MVC's endpoints: applies to the endpoints of plug-in controllers only.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Apply(EndpointBuilder endpointBuilder)
    {
        var controllerActionDescriptor = endpointBuilder.Metadata.OfType<ControllerActionDescriptor>().FirstOrDefault();
        PluginRequests? pluginRequests = null;
        lock (_gateLock)
        {
            if (controllerActionDescriptor is not null)
            {
                _plugins.TryGetValue(controllerActionDescriptor.ControllerTypeInfo.Assembly, out pluginRequests);
            }
        }

        if (pluginRequests is null)
        {
            return;
        }

        endpointBuilder.Metadata.Add(new PluginEndpointMetadata(pluginRequests.PluginKey));
        Conventions.Apply(endpointBuilder);
        if (endpointBuilder.RequestDelegate is { } inner)
        {
            var template = (endpointBuilder as RouteEndpointBuilder)?.RoutePattern.RawText ?? controllerActionDescriptor!.AttributeRouteInfo?.Template ?? string.Empty;
            endpointBuilder.RequestDelegate = PluginRequestHandler.Wrap(inner, pluginRequests, template, endpointBuilder.DisplayName);
        }
    }

    /// <summary>The finally convention on MVC's endpoints: applies to the endpoints of plug-in controllers only.</summary>
    private void ApplyFinally(EndpointBuilder endpointBuilder)
    {
        if (endpointBuilder.Metadata.OfType<PluginEndpointMetadata>().Any())
        {
            Conventions.ApplyFinally(endpointBuilder);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The controllers of plug-in '{PluginKey}' could not be added. The plug-in stays loaded without them.")]
    private static partial void LogAddFailed(ILogger logger, Exception exception, string pluginKey);
}
