using System.Diagnostics;
using System.Runtime.CompilerServices;
using EByte.Splicer.Extensions;
using EByte.Splicer.Loading;
using EByte.Splicer.Metadata;

namespace EByte.Splicer.Lifecycle;

/// <summary>
/// Carries out load plans and unload orders for <see cref="PluginHost"/>: starts and stops the
/// plug-ins, keeps the table up to date and raises the notifications. Not thread-safe; the host locks.
/// A failing notification handler is recorded but never stops a load or unload halfway.
/// </summary>
/// <param name="plugins">The host's table.</param>
/// <param name="lifecycle">Starts and stops single plug-ins.</param>
/// <param name="extensions">Notifies <see cref="IExtensions{T}"/> subscribers.</param>
/// <param name="events">Raises the host's public events.</param>
internal sealed class PluginTransitions(
    PluginTable plugins,
    PluginLifecycle lifecycle,
    ExtensionRegistry extensions,
    IPluginHostEvents events)
{
    /// <summary>
    /// Loads the plan's plug-ins in order. A plug-in that fails to start is skipped together with
    /// everything that depends on it; unrelated plug-ins are still loaded.
    /// </summary>
    /// <param name="plan">The load plan, dependencies first.</param>
    /// <param name="failedEarlier">Plug-ins that failed before the plan (error by key); their dependents are skipped too.</param>
    /// <returns>The loaded plug-ins and the error messages of the skipped ones.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public (List<PluginDescriptor> Loaded, List<string> Failures) Load(
        IReadOnlyList<PlannedLoad> plan,
        IReadOnlyDictionary<string, string>? failedEarlier = null)
    {
        var loaded = new List<PluginDescriptor>();
        var failures = failedEarlier?.Values.ToList() ?? [];
        var failed = new HashSet<string>(failedEarlier?.Keys ?? [], PluginKeyFormat.Comparer);
        foreach (var step in plan)
        {
            if (step.DependencyKeys.FirstOrDefault(failed.Contains) is { } failedDependency)
            {
                failed.Add(step.Plugin.Key);
                failures.Add($"Plug-in '{step.Plugin.Key}' was not loaded because '{failedDependency}' failed.");
                continue;
            }

            try
            {
                var dependencies = step.DependencyKeys.Select(key => plugins[key]).ToList();
                lifecycle.Start(step.Plugin, dependencies, plugins.Add, plugins.Remove);
            }
            catch (PluginException ex)
            {
                failed.Add(step.Plugin.Key);
                failures.Add(ex.Message);
                continue;
            }

            plugins.PublishStarted();
            loaded.Add(step.Plugin);
            foreach (var error in extensions.Notify(plugins[step.Plugin.Key], ExtensionChange.Added))
            {
                Trace.TraceWarning($"Splicer: an IExtensions handler failed after '{step.Plugin.Key}' was loaded: {error}");
            }

            if (Raise(events.OnLoaded, step.Plugin) is { } loadedError)
            {
                Trace.TraceWarning($"Splicer: a PluginLoaded handler failed for '{step.Plugin.Key}': {loadedError}");
            }
        }

        return (loaded, failures);
    }

    /// <summary>Stops and unloads plug-ins in the given order. Errors are recorded in the result.</summary>
    /// <param name="order">The keys, dependents first.</param>
    /// <param name="result">Receives the load contexts and the errors.</param>
    public void Unload(IEnumerable<string> order, UnloadResult result)
    {
        foreach (var key in order)
        {
            UnloadOne(key, result);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void UnloadOne(string key, UnloadResult result)
    {
        var plugin = plugins[key];
        if (Raise(events.OnUnloading, plugin.Descriptor) is { } unloadingError)
        {
            result.AddStopError(key, unloadingError);
        }

        // From here on the plug-in's services are no longer handed out, so handlers that refresh
        // their extension list cannot pick up the plug-in that is going away.
        plugins.MarkUnloading(plugin);
        foreach (var error in extensions.Notify(plugin, ExtensionChange.Removed))
        {
            result.AddStopError(key, error);
        }

        plugins.Remove(plugin);
        PluginLifecycle.Stop(plugin, result);
        if (Raise(events.OnUnloaded, plugin.Descriptor) is { } unloadedError)
        {
            result.AddStopError(key, unloadedError);
        }
    }

    private static Exception? Raise(Action<PluginDescriptor> handler, PluginDescriptor plugin)
    {
        try
        {
            handler(plugin);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
