using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Primitives;

namespace Splicer.AspNetCore;

/// <summary>
/// The application's view on all plug-in endpoints. Follows the plug-in host: adds a plug-in's
/// endpoints when it is loaded, and when it is being unloaded removes them, tells routing through
/// the change token and waits for the plug-in's in-flight requests.
/// </summary>
internal sealed partial class PluginEndpointDataSource : EndpointDataSource, IDisposable
{
    private readonly Lock _gate = new();
    private readonly List<PluginEndpointSet> _plugins = [];
    private readonly PluginHost _host;
    private readonly IServiceProvider _hostServices;
    private readonly PluginEndpointOptions _options;
    private readonly ILogger _logger;
    private IEndpointRouteBuilder? _hostRoutes;
    private IReadOnlyList<Endpoint> _endpoints = [];
    private CancellationTokenSource _changed = new();

    /// <summary>Initializes a new instance.</summary>
    /// <param name="host">The plug-in host to follow.</param>
    /// <param name="hostServices">The application's service provider.</param>
    /// <param name="options">The options.</param>
    /// <param name="logger">Receives errors and drain timeouts.</param>
    public PluginEndpointDataSource(PluginHost host, IServiceProvider hostServices, PluginEndpointOptions options, ILogger logger)
    {
        _host = host;
        _hostServices = hostServices;
        _options = options;
        _logger = logger;
    }

    /// <summary>Gets the conventions for all plug-in endpoints.</summary>
    public PluginEndpointConventions Conventions { get; } = new();

    /// <inheritdoc />
    public override IReadOnlyList<Endpoint> Endpoints => Volatile.Read(ref _endpoints);

    /// <inheritdoc />
    public override IChangeToken GetChangeToken()
    {
        lock (_gate)
        {
            return new CancellationChangeToken(_changed.Token);
        }
    }

    /// <summary>Starts following the plug-in host and adds the plug-ins that are already loaded.</summary>
    /// <param name="hostRoutes">The application's route builder.</param>
    /// <exception cref="InvalidOperationException">Already attached.</exception>
    public void Attach(IEndpointRouteBuilder hostRoutes)
    {
        lock (_gate)
        {
            if (_hostRoutes is not null)
            {
                throw new InvalidOperationException("MapPluginEndpoints() can only be called once.");
            }

            _hostRoutes = hostRoutes;
        }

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
    }

    private void OnPluginLoaded(object? sender, PluginEventArgs e) => Add(e.Plugin.Id);

    private void OnPluginUnloading(object? sender, PluginEventArgs e) => Remove(e.Plugin.Id);

    private void Add(string pluginId)
    {
        lock (_gate)
        {
            if (_plugins.Exists(p => p.PluginId == pluginId))
            {
                return;
            }

            PluginEndpointSet? set;
            try
            {
                set = PluginEndpointFactory.Create(pluginId, _host.GetPluginServices(pluginId), _hostServices, _hostRoutes!, Conventions);
            }
            catch (Exception ex)
            {
                // The plug-in stays loaded; failing here would break loading the plug-ins after it.
                LogMapFailed(_logger, ex, pluginId);
                return;
            }

            if (set is not null)
            {
                _plugins.Add(set);
                Publish();
            }
        }
    }

    private void Remove(string pluginId)
    {
        PluginEndpointSet? set;
        lock (_gate)
        {
            set = _plugins.Find(p => p.PluginId == pluginId);
            if (set is null)
            {
                return;
            }

            _plugins.Remove(set);
            Publish();
        }

        // Outside the lock, so routing can read the new endpoints while we wait.
        if (!set.Requests.Drain(_options.DrainTimeout))
        {
            LogDrainTimeout(_logger, pluginId, set.Requests.Count, _options.DrainTimeout);
        }

        // ASP.NET Core and System.Text.Json remember the plug-in's types in process-wide caches.
        ParameterBindingCacheCleanup.RemovePluginTypes();
        JsonAccessorCacheEviction.Schedule();
    }

    /// <summary>Publishes the current endpoints and tells routing that they changed.</summary>
    private void Publish()
    {
        Volatile.Write(ref _endpoints, _plugins.SelectMany(p => p.Endpoints).ToList());
        var changed = _changed;
        _changed = new CancellationTokenSource();
        changed.Cancel();
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "The endpoints of plug-in '{PluginId}' could not be mapped. The plug-in stays loaded without endpoints.")]
    private static partial void LogMapFailed(ILogger logger, Exception exception, string pluginId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Plug-in '{PluginId}' is unloaded while {Count} request(s) are still running after {Timeout}. It stays in memory until they end.")]
    private static partial void LogDrainTimeout(ILogger logger, string pluginId, int count, TimeSpan timeout);
}
