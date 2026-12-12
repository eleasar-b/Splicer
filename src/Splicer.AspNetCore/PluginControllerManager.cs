using System.Reflection;
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Splicer.AspNetCore;

/// <summary>
/// Follows the plug-in host and adds each plug-in's MVC controllers to the application while the
/// plug-in is loaded. Its main assembly becomes an <see cref="AssemblyPart"/>, and a convention on the
/// MVC endpoints runs each request to a plug-in controller in the plug-in's container. Before a
/// plug-in is unloaded, its controllers are removed, its in-flight requests are drained and its types
/// are removed from framework caches.
/// </summary>
internal sealed partial class PluginControllerManager : IDisposable
{
    private readonly Lock _gate = new();
    private readonly Dictionary<Assembly, PluginRequests> _plugins = [];
    private readonly PluginHost _host;
    private readonly ApplicationPartManager _parts;
    private readonly PluginActionDescriptorChangeProvider _changes;
    private readonly PluginControllerOptions _options;
    private readonly ILogger _logger;
    private readonly IDisposable? _mvcHotReload;
    private readonly MvcCaches _mvcCaches;
    private readonly CancellationTokenSource _stopping = new();
    private bool _attached;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="host">The plug-in host to follow.</param>
    /// <param name="hostServices">The application's service provider.</param>
    /// <param name="parts">MVC's application parts.</param>
    /// <param name="changes">Tells MVC to rebuild its actions.</param>
    /// <param name="options">The options.</param>
    /// <param name="logger">Receives errors and drain timeouts.</param>
    public PluginControllerManager(
        PluginHost host,
        IServiceProvider hostServices,
        ApplicationPartManager parts,
        PluginActionDescriptorChangeProvider changes,
        PluginControllerOptions options,
        ILogger logger)
    {
        _host = host;
        _parts = parts;
        _changes = changes;
        _options = options;
        _logger = logger;
        _mvcHotReload = HotReloadCaches.CreateMvcHotReloadService(hostServices);
        _mvcCaches = new MvcCaches(hostServices);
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
        lock (_gate)
        {
            if (_attached)
            {
                throw new InvalidOperationException("MapPluginControllers() can only be called once.");
            }

            _attached = true;
        }

        WarnAboutMissingCacheTargets();

        // MVC reads the application parts lazily on request threads, without a lock. Building the
        // actions now means that later changes are only read by the rebuild that NotifyChanged runs
        // on this side. Other readers of the parts (ApiExplorer, view components) are not synchronized.
        _ = endpoints.ServiceProvider.GetService<IActionDescriptorCollectionProvider>()?.ActionDescriptors;

        // MapControllers is idempotent: it reuses the application's controller data source.
        var controllers = endpoints.MapControllers();
        controllers.Add(Apply);
        controllers.Finally(ApplyFinally);
        _host.PluginLoaded += OnPluginLoaded;
        _host.PluginUnloading += OnPluginUnloading;
        foreach (var plugin in _host.Plugins)
        {
            Add(plugin.Id);
        }
    }

    /// <summary>Stops following the plug-in host.</summary>
    public void Dispose()
    {
        _host.PluginLoaded -= OnPluginLoaded;
        _host.PluginUnloading -= OnPluginUnloading;
        _stopping.Cancel();
        _stopping.Dispose();
        _mvcHotReload?.Dispose();
    }

    /// <summary>Checks whether an assembly contains controllers, the way MVC finds them.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool HasControllers(Assembly assembly)
    {
        var parts = new ApplicationPartManager();
        parts.ApplicationParts.Add(new AssemblyPart(assembly));
        parts.FeatureProviders.Add(new ControllerFeatureProvider());
        var feature = new ControllerFeature();
        parts.PopulateFeature(feature);
        return feature.Controllers.Count > 0;
    }

    private void OnPluginLoaded(object? sender, PluginEventArgs e) => Add(e.Plugin.Id);

    private void OnPluginUnloading(object? sender, PluginEventArgs e) => Remove(e.Plugin.Id);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Add(string pluginId)
    {
        Assembly? added = null;
        try
        {
            var services = _host.GetPluginServices(pluginId);
            if (services.GetService<PluginInfo>()?.Assembly is not { } assembly || !HasControllers(assembly))
            {
                return;
            }

            lock (_gate)
            {
                if (!_plugins.TryAdd(assembly, new PluginRequests(pluginId, services)))
                {
                    return;
                }

                _parts.ApplicationParts.Add(new AssemblyPart(assembly));
                added = assembly;
            }

            _changes.NotifyChanged();

            // Attach adds the plug-ins it found outside the host's lock; one of them may have been
            // unloaded in the meantime, before its entry existed. The host's lock orders this check
            // after such an unload.
            if (!_host.IsLoaded(pluginId) || !ReferenceEquals(_host.GetPluginServices(pluginId), services))
            {
                Remove(pluginId);
            }
        }
        catch (Exception ex)
        {
            // The plug-in stays loaded; failing here would break loading the plug-ins after it.
            if (added is not null && Detach(added) is not null)
            {
                Step("NotifyChanged", _changes.NotifyChanged);
            }

            LogAddFailed(_logger, ex, pluginId);
        }
    }

    /// <summary>
    /// Removes a plug-in's controllers, drains its requests and cleans the caches. Runs inside the
    /// host's unload, so nothing here may throw: each step logs its own failure.
    /// </summary>
    private void Remove(string pluginId)
    {
        PluginRequests? plugin;
        lock (_gate)
        {
            var assembly = _plugins.FirstOrDefault(p => p.Value.PluginId == pluginId).Key;
            plugin = assembly is null ? null : Detach(assembly);
        }

        if (plugin is null)
        {
            return;
        }

        // MVC rebuilds its actions and endpoints right away; new requests get 404.
        Step("NotifyChanged", _changes.NotifyChanged);
        var drained = plugin.InFlight.Drain(_options.DrainTimeout);
        RemovePluginTypesFromCaches();
        if (!drained)
        {
            // The requests that are still running fill the caches again; clean up once they are done.
            LogDrainTimeout(_logger, pluginId, plugin.InFlight.Count, _options.DrainTimeout);
            _ = CleanUpAfterRequestsAsync(plugin.InFlight);
        }
    }

    /// <summary>Removes a plug-in's entry and application part.</summary>
    /// <returns>The removed entry, or null if there was none.</returns>
    private PluginRequests? Detach(Assembly assembly)
    {
        lock (_gate)
        {
            if (!_plugins.Remove(assembly, out var plugin))
            {
                return null;
            }

            foreach (var part in _parts.ApplicationParts.OfType<AssemblyPart>().Where(p => p.Assembly == assembly).ToList())
            {
                _parts.ApplicationParts.Remove(part);
            }

            return plugin;
        }
    }

    private async Task CleanUpAfterRequestsAsync(InFlightRequests inFlight)
    {
        try
        {
            await inFlight.Drained.WaitAsync(_stopping.Token).ConfigureAwait(false);
            RemovePluginTypesFromCaches();
        }
        catch (OperationCanceledException)
        {
            // The application is shutting down.
        }
    }

    private void RemovePluginTypesFromCaches()
    {
        FrameworkCaches.RemovePluginTypes(LogCleanupFailed);
        Step("MVC caches", _mvcCaches.Clear);
    }

    private void Step(string name, Action step) => FrameworkCaches.Run(name, step, LogCleanupFailed);

    private void LogCleanupFailed(string step, Exception ex) => LogCleanupFailed(_logger, ex, step);

    private void WarnAboutMissingCacheTargets()
    {
        var missing = FrameworkCaches.MissingTargets().Concat(_mvcCaches.MissingTargets()).ToList();
        if (missing.Count > 0)
        {
            LogMissingCacheTargets(_logger, string.Join(", ", missing));
        }
    }

    /// <summary>The convention on MVC's endpoints: applies to the endpoints of plug-in controllers only.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Apply(EndpointBuilder builder)
    {
        var action = builder.Metadata.OfType<ControllerActionDescriptor>().FirstOrDefault();
        PluginRequests? plugin = null;
        lock (_gate)
        {
            if (action is not null)
            {
                _plugins.TryGetValue(action.ControllerTypeInfo.Assembly, out plugin);
            }
        }

        if (plugin is null)
        {
            return;
        }

        builder.Metadata.Add(new PluginEndpointMetadata(plugin.PluginId));
        Conventions.Apply(builder);
        if (builder.RequestDelegate is { } inner)
        {
            var template = (builder as RouteEndpointBuilder)?.RoutePattern.RawText ?? action!.AttributeRouteInfo?.Template ?? string.Empty;
            builder.RequestDelegate = PluginRequestHandler.Wrap(inner, plugin, template, builder.DisplayName);
        }
    }

    /// <summary>The finally convention on MVC's endpoints: applies to the endpoints of plug-in controllers only.</summary>
    private void ApplyFinally(EndpointBuilder builder)
    {
        if (builder.Metadata.OfType<PluginEndpointMetadata>().Any())
        {
            Conventions.ApplyFinally(builder);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cleaning up after a plug-in failed in step '{Step}'. The plug-in may stay in memory.")]
    private static partial void LogCleanupFailed(ILogger logger, Exception exception, string step);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Splicer cannot find these framework caches in this ASP.NET Core version: {Targets}. Unloaded plug-ins may stay in memory.")]
    private static partial void LogMissingCacheTargets(ILogger logger, string targets);

    [LoggerMessage(Level = LogLevel.Error, Message = "The controllers of plug-in '{PluginId}' could not be added. The plug-in stays loaded without them.")]
    private static partial void LogAddFailed(ILogger logger, Exception exception, string pluginId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Plug-in '{PluginId}' is unloaded while {Count} request(s) are still running after {Timeout}. It stays in memory until they end.")]
    private static partial void LogDrainTimeout(ILogger logger, string pluginId, int count, TimeSpan timeout);
}
