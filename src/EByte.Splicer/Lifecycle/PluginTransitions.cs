using System.Diagnostics;
using System.Runtime.CompilerServices;
using EByte.Splicer.Diagnostics;
using EByte.Splicer.Extensions;
using EByte.Splicer.Loading;
using EByte.Splicer.Metadata;

namespace EByte.Splicer.Lifecycle;

/// <summary>
/// Carries out load plans and unload orders for <see cref="PluginHost"/>: starts and stops the
/// plug-ins, keeps the table up to date and raises the notifications. Not thread-safe; the host locks.
/// A failing notification handler is recorded but never stops a load or unload halfway.
/// </summary>
/// <param name="pluginTable">The host's table.</param>
/// <param name="pluginLifecycle">Starts and stops single plug-ins.</param>
/// <param name="extensionRegistry">Notifies <see cref="IExtensions{T}"/> subscribers.</param>
/// <param name="pluginHostEvents">Raises the host's public events.</param>
internal sealed class PluginTransitions(
    PluginTable pluginTable,
    PluginLifecycle pluginLifecycle,
    ExtensionRegistry extensionRegistry,
    IPluginHostEvents pluginHostEvents)
{
    /// <summary>Loads the plan's plug-ins like <see cref="Load"/> and throws if any of them failed.</summary>
    /// <param name="plan">The load plan, dependencies first.</param>
    /// <param name="unloadResult">The unload of the old generation when reloading, for the exception.</param>
    /// <param name="failedEarlier">Plug-ins that failed before the plan (error by key).</param>
    /// <returns>The loaded plug-ins.</returns>
    /// <exception cref="PluginException">A plug-in failed; the exception lists the loaded ones.</exception>
    public List<PluginDescriptor> LoadOrThrow(IReadOnlyList<PlannedLoad> plan, UnloadResult? unloadResult, IReadOnlyDictionary<string, string>? failedEarlier = null)
    {
        var (loaded, failures) = Load(plan, failedEarlier);
        if (failures.Count > 0)
        {
            throw new PluginException(string.Join(Environment.NewLine, failures), loaded, unloadResult);
        }

        return loaded;
    }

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
        foreach (var stepPlannedLoad in plan)
        {
            if (stepPlannedLoad.DependencyKeys.FirstOrDefault(failed.Contains) is { } failedDependency)
            {
                failed.Add(stepPlannedLoad.Plugin.Key);
                failures.Add($"Plug-in '{stepPlannedLoad.Plugin.Key}' was not loaded because '{failedDependency}' failed.");
                continue;
            }

            try
            {
                var dependencies = stepPlannedLoad.DependencyKeys.Select(key => pluginTable[key]).ToList();
                pluginLifecycle.Start(stepPlannedLoad.Plugin, dependencies, pluginTable.Add, pluginTable.Remove);
            }
            catch (PluginException ex)
            {
                failed.Add(stepPlannedLoad.Plugin.Key);
                failures.Add(ex.Message);
                continue;
            }

            pluginTable.PublishStarted();
            loaded.Add(stepPlannedLoad.Plugin);
            foreach (var exception in extensionRegistry.Notify(pluginTable[stepPlannedLoad.Plugin.Key], ExtensionChange.Added))
            {
                Trace.TraceWarning($"Splicer: an IExtensions handler failed after '{stepPlannedLoad.Plugin.Key}' was loaded: {exception}");
            }

            if (Raise(pluginHostEvents.OnLoaded, stepPlannedLoad.Plugin) is { } loadedErrorException)
            {
                Trace.TraceWarning($"Splicer: a PluginLoaded handler failed for '{stepPlannedLoad.Plugin.Key}': {loadedErrorException}");
            }
        }

        return (loaded, failures);
    }

    /// <summary>Stops and unloads plug-ins in the given order. Errors are recorded in the result.</summary>
    /// <param name="order">The keys, dependents first.</param>
    /// <param name="leakDetector">Explains leaks if the plug-ins stay in memory.</param>
    /// <returns>The load contexts and the errors.</returns>
    public UnloadResult Unload(IEnumerable<string> order, LeakDetector leakDetector)
    {
        var unloadResult = new UnloadResult(leakDetector);
        foreach (var key in order)
        {
            UnloadOne(key, unloadResult);
        }

        return unloadResult;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void UnloadOne(string key, UnloadResult unloadResult)
    {
        var loadedPlugin = pluginTable[key];
        if (Raise(pluginHostEvents.OnUnloading, loadedPlugin.Descriptor) is { } unloadingErrorException)
        {
            unloadResult.AddStopError(key, unloadingErrorException);
        }

        // From here on the plug-in's services are no longer handed out, so handlers that refresh
        // their extension list cannot pick up the plug-in that is going away.
        pluginTable.MarkUnloading(loadedPlugin);
        foreach (var exception in extensionRegistry.Notify(loadedPlugin, ExtensionChange.Removed))
        {
            unloadResult.AddStopError(key, exception);
        }

        pluginTable.Remove(loadedPlugin);
        pluginLifecycle.Stop(loadedPlugin, unloadResult);
        if (Raise(pluginHostEvents.OnUnloaded, loadedPlugin.Descriptor) is { } unloadedErrorException)
        {
            unloadResult.AddStopError(key, unloadedErrorException);
        }
    }

    private static Exception? Raise(Action<PluginDescriptor> handler, PluginDescriptor pluginDescriptor)
    {
        try
        {
            handler(pluginDescriptor);
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
