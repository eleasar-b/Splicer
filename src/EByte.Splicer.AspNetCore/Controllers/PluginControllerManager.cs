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
    private readonly Lock _gate = new(); // guards _plugins; Apply takes it inside MVC's rebuild
    private readonly Lock _partsGate = new(); // serializes changes to the parts with MVC's rebuild
    private readonly Dictionary<Assembly, PluginRequests> _plugins = [];
    private readonly PluginHost _host;
    private readonly ApplicationPartManager _parts;
    private readonly PluginActionDescriptorChangeProvider _changes;
    private readonly PluginControllerOptions _options;
    private readonly ILogger _logger;
    private readonly PluginCacheCleanup _cleanup;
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
        _cleanup = new PluginCacheCleanup(hostServices, logger);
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

        _cleanup.WarnAboutMissingTargets();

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
            Add(plugin.Key);
        }
    }

    /// <summary>Gets the key of the plug-in whose controllers an assembly contains.</summary>
    /// <param name="assembly">The assembly.</param>
    /// <returns>The plug-in key, or null if the assembly is not a plug-in with controllers.</returns>
    public string? FindKey(Assembly assembly)
    {
        lock (_gate)
        {
            return _plugins.TryGetValue(assembly, out var plugin) ? plugin.PluginKey : null;
        }
    }

    /// <summary>Stops following the plug-in host.</summary>
    public void Dispose()
    {
        _host.PluginLoaded -= OnPluginLoaded;
        _host.PluginUnloading -= OnPluginUnloading;
        _cleanup.Dispose();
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

    private void OnPluginLoaded(object? sender, PluginEventArgs e) => Add(e.Plugin.Key);

    private void OnPluginUnloading(object? sender, PluginEventArgs e) => Remove(e.Plugin.Key);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void Add(string pluginKey)
    {
        Assembly? added = null;
        try
        {
            var services = _host.GetPluginServices(pluginKey);
            if (services.GetService<PluginInfo>()?.Assembly is not { } assembly || !HasControllers(assembly))
            {
                return;
            }

            lock (_partsGate)
            {
                lock (_gate)
                {
                    if (!_plugins.TryAdd(assembly, new PluginRequests(pluginKey, services)))
                    {
                        return;
                    }
                }

                added = assembly;
                _parts.ApplicationParts.Add(new AssemblyPart(assembly));
                _changes.NotifyChanged();
            }

            // Attach adds the plug-ins it found outside the host's lock; one of them may have been
            // unloaded in the meantime, before its entry existed. The host's lock orders this check
            // after such an unload.
            if (!_host.IsLoaded(pluginKey) || !ReferenceEquals(_host.GetPluginServices(pluginKey), services))
            {
                Remove(pluginKey);
            }
        }
        catch (Exception ex)
        {
            // The plug-in stays loaded; failing here would break loading the plug-ins after it.
            if (added is not null)
            {
                Detach(added);
            }

            // A plug-in that was unloaded while it was added is no error.
            if (_host.IsLoaded(pluginKey))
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
        lock (_gate)
        {
            assembly = _plugins.FirstOrDefault(p => p.Value.PluginKey == pluginKey).Key;
        }

        if (assembly is null || Detach(assembly) is not { } plugin)
        {
            return;
        }

        var drained = plugin.InFlight.Drain(_options.DrainTimeout);
        _cleanup.AfterUnload(pluginKey, plugin.InFlight, drained, _options.DrainTimeout);
    }

    /// <summary>
    /// Removes a plug-in's entry and application part. MVC rebuilds its actions and endpoints right
    /// away; new requests to the plug-in get 404.
    /// </summary>
    /// <returns>The removed entry, or null if there was none.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private PluginRequests? Detach(Assembly assembly)
    {
        lock (_partsGate)
        {
            lock (_gate)
            {
                if (!_plugins.ContainsKey(assembly))
                {
                    return null;
                }
            }

            // The part goes first: if MVC rebuilds in between (dotnet watch), the controllers must not
            // be mapped again without the entry that counts their requests for the drain
            foreach (var part in _parts.ApplicationParts.OfType<AssemblyPart>().Where(p => p.Assembly == assembly).ToList())
            {
                _parts.ApplicationParts.Remove(part);
            }

            PluginRequests? plugin;
            lock (_gate)
            {
                _plugins.Remove(assembly, out plugin);
            }

            _cleanup.Step("NotifyChanged", _changes.NotifyChanged);
            return plugin;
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

        builder.Metadata.Add(new PluginEndpointMetadata(plugin.PluginKey));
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

    [LoggerMessage(Level = LogLevel.Error, Message = "The controllers of plug-in '{PluginKey}' could not be added. The plug-in stays loaded without them.")]
    private static partial void LogAddFailed(ILogger logger, Exception exception, string pluginKey);
}
