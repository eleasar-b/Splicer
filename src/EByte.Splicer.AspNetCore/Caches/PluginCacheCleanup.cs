using EByte.Splicer.AspNetCore.Requests;
using Microsoft.Extensions.Logging;

namespace EByte.Splicer.AspNetCore.Caches;

/// <summary>
/// Removes an unloaded plug-in's types from ASP.NET Core's caches, right away and, if requests were
/// still running, once more after they ended. No method throws: each step logs its own failure.
/// </summary>
internal sealed partial class PluginCacheCleanup : IDisposable
{
    private readonly ILogger _logger;
    private readonly IDisposable? _mvcHotReload;
    private readonly MvcCaches _mvcCaches;
    private readonly CancellationTokenSource _stopping = new();

    /// <summary>Initializes a new instance.</summary>
    /// <param name="hostServices">The application's service provider.</param>
    /// <param name="logger">Receives failed steps and drain timeouts.</param>
    public PluginCacheCleanup(IServiceProvider hostServices, ILogger logger)
    {
        _logger = logger;
        _mvcHotReload = HotReloadCaches.CreateMvcHotReloadService(hostServices);
        _mvcCaches = new MvcCaches(hostServices);
    }

    /// <summary>Logs a warning if this ASP.NET Core version lacks caches that Splicer cleans up.</summary>
    public void WarnAboutMissingTargets()
    {
        var missing = FrameworkCaches.MissingTargets().Concat(_mvcCaches.MissingTargets()).ToList();
        if (missing.Count > 0)
        {
            LogMissingCacheTargets(_logger, string.Join(", ", missing));
        }
    }

    /// <summary>Cleans the caches after a plug-in's controllers were removed and its requests drained.</summary>
    /// <param name="pluginKey">The plug-in key, for the log.</param>
    /// <param name="inFlight">The plug-in's requests.</param>
    /// <param name="drained">False if requests were still running when the drain timed out.</param>
    /// <param name="timeout">The drain timeout, for the log.</param>
    public void AfterUnload(string pluginKey, InFlightRequests inFlight, bool drained, TimeSpan timeout)
    {
        RemovePluginTypes();
        if (!drained)
        {
            // The requests that are still running fill the caches again; clean up once they are done.
            LogDrainTimeout(_logger, pluginKey, inFlight.Count, timeout);
            _ = CleanUpAfterRequestsAsync(inFlight);
        }
    }

    /// <summary>Runs one step and logs its failure.</summary>
    /// <param name="name">The step's name, for the log.</param>
    /// <param name="step">The step.</param>
    public void Step(string name, Action step) => FrameworkCaches.Run(name, step, LogCleanupFailed);

    /// <summary>Stops waiting for running requests.</summary>
    public void Dispose()
    {
        _stopping.Cancel();
        _stopping.Dispose();
        _mvcHotReload?.Dispose();
    }

    private async Task CleanUpAfterRequestsAsync(InFlightRequests inFlight)
    {
        try
        {
            await inFlight.Drained.WaitAsync(_stopping.Token).ConfigureAwait(false);
            RemovePluginTypes();
        }
        catch (OperationCanceledException)
        {
            // The application is shutting down.
        }
    }

    private void RemovePluginTypes()
    {
        FrameworkCaches.RemovePluginTypes(LogCleanupFailed);
        Step("MVC caches", _mvcCaches.Clear);
    }

    private void LogCleanupFailed(string step, Exception ex) => LogCleanupFailed(_logger, ex, step);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Cleaning up after a plug-in failed in step '{Step}'. The plug-in may stay in memory.")]
    private static partial void LogCleanupFailed(ILogger logger, Exception exception, string step);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Splicer cannot find these framework caches in this ASP.NET Core version: {Targets}. Unloaded plug-ins may stay in memory.")]
    private static partial void LogMissingCacheTargets(ILogger logger, string targets);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Plug-in '{PluginKey}' is unloaded while {Count} request(s) are still running after {Timeout}. It stays in memory until they end.")]
    private static partial void LogDrainTimeout(ILogger logger, string pluginKey, int count, TimeSpan timeout);
}
