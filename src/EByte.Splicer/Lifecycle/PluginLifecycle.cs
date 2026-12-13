using System.Diagnostics;
using System.Runtime.CompilerServices;
using EByte.Splicer.Loading;
using EByte.Splicer.Services;
using EByte.Splicer.Telemetry;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Lifecycle;

/// <summary>Starts a single plug-in in a new load context and stops it again.</summary>
/// <param name="sharedAssemblies">Assembly names shared by host and plug-ins.</param>
/// <param name="pluginServiceBuilder">Builds each plug-in's container.</param>
/// <param name="disposePluginMeters">Whether to dispose the plug-in's meters on unload; see <see cref="SplicerOptions.DisposePluginMeters"/>.</param>
internal sealed class PluginLifecycle(IReadOnlySet<string> sharedAssemblies, PluginServiceBuilder pluginServiceBuilder, bool disposePluginMeters)
{
    /// <summary>Loads, configures and starts a plug-in.</summary>
    /// <param name="pluginDescriptor">The plug-in.</param>
    /// <param name="dependencies">The loaded plug-ins it depends on.</param>
    /// <param name="register">
    /// Adds the plug-in to the host's table. Called before <see cref="IPlugin.OnStarted"/>, so the
    /// plug-in can already be found while it starts.
    /// </param>
    /// <param name="unregister">Removes exactly this plug-in from the table again if starting fails.</param>
    /// <exception cref="PluginException">
    /// The plug-in could not be loaded or started. It carries no inner exception, because an
    /// exception from plug-in code would keep the plug-in in memory; the message contains the details.
    /// </exception>
    // NoInlining: locals holding plug-in types must not end up in the caller's stack frame,
    // otherwise they keep the load context alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Start(PluginDescriptor pluginDescriptor, List<LoadedPlugin> dependencies, Action<LoadedPlugin> register, Action<LoadedPlugin> unregister)
    {
        var pluginLoadContext = new PluginLoadContext(pluginDescriptor, sharedAssemblies, dependencies.Select(d => d.Context).ToList());
        string? failure = null;
        var started = false;
        try
        {
            failure = TryStart(pluginDescriptor, dependencies, pluginLoadContext, register, unregister);
            started = failure is null;
        }
        finally
        {
            if (!started)
            {
                pluginLoadContext.Unload();
            }
        }

        if (failure is not null)
        {
            throw new PluginException(failure);
        }
    }

    /// <summary>
    /// Stops a plug-in, disposes its container and meters and unloads its load context. Exceptions
    /// are recorded in <paramref name="unloadResult"/>; the plug-in is unloaded anyway.
    /// </summary>
    /// <param name="loadedPlugin">The plug-in, already removed from the host's table.</param>
    /// <param name="unloadResult">Receives the load context and any errors.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Stop(LoadedPlugin loadedPlugin, UnloadResult unloadResult)
    {
        try
        {
            loadedPlugin.Instance.OnStopping();
        }
        catch (Exception ex)
        {
            unloadResult.AddStopError(loadedPlugin.Key, ex);
        }

        if (DisposeServices(loadedPlugin.Services) is { } exception)
        {
            unloadResult.AddStopError(loadedPlugin.Key, exception);
        }

        if (disposePluginMeters)
        {
            DisposeMeters(loadedPlugin);
        }

        loadedPlugin.Context.Unload();
        unloadResult.Add(loadedPlugin.Key, new WeakReference(loadedPlugin.Context, trackResurrection: false));
    }

    /// <summary>Starts the plug-in and returns null, or rolls back and returns the error text.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private string? TryStart(
        PluginDescriptor pluginDescriptor,
        List<LoadedPlugin> dependencies,
        PluginLoadContext pluginLoadContext,
        Action<LoadedPlugin> register,
        Action<LoadedPlugin> unregister)
    {
        IPlugin? plugin = null;
        ServiceProvider? serviceProvider = null;
        LoadedPlugin? loadedPlugin = null;
        var started = false;
        try
        {
            plugin = PluginActivator.Create(pluginDescriptor, pluginLoadContext);
            serviceProvider = pluginServiceBuilder.Build(pluginDescriptor, plugin, dependencies, out var ownDescriptors, out var allDescriptors);
            loadedPlugin = new LoadedPlugin(pluginDescriptor, dependencies, pluginLoadContext, plugin, serviceProvider, ownDescriptors, allDescriptors);
            register(loadedPlugin);
            started = true;
            plugin.OnStarted(serviceProvider);
            return null;
        }
        catch (Exception ex)
        {
            if (loadedPlugin is not null)
            {
                unregister(loadedPlugin);
            }

            // OnStarted may have started timers or threads halfway; give the plug-in the chance to stop them.
            if (started)
            {
                try
                {
                    plugin!.OnStopping();
                }
                catch (Exception)
                {
                    // The start failure is what the caller needs to see.
                }
            }

            DisposeServices(serviceProvider);
            return ex is PluginException
                ? PluginError.Describe(ex, e => e.Message)
                : $"Plug-in '{pluginDescriptor.Key}' could not be loaded: {PluginError.Describe(ex, e => e.ToString())}";
        }
    }

    /// <summary>
    /// Disposes the meters whose instrument callbacks are plug-in code: the runtime's list of all
    /// meters would keep the plug-in in memory. Logs a warning on failure; unloading goes on.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void DisposeMeters(LoadedPlugin loadedPlugin)
    {
        try
        {
            if (!PluginMeters.CanReadCallbacks)
            {
                Trace.TraceWarning($"Splicer: this .NET version hides the callbacks of observable instruments; the meters of '{loadedPlugin.Key}' are not disposed.");
                return;
            }

            foreach (var meter in PluginMeters.FindOwnedBy(loadedPlugin.Context))
            {
                meter.Dispose();
            }
        }
        catch (Exception ex)
        {
            Trace.TraceWarning($"Splicer: disposing the meters of '{loadedPlugin.Key}' failed: {ex}");
        }
    }

    /// <summary>
    /// Disposes a plug-in's container. <see cref="IAsyncDisposable.DisposeAsync"/> also disposes
    /// services that only implement <see cref="IAsyncDisposable"/>; <c>Dispose</c> would throw there.
    /// </summary>
    /// <returns>The exception, or null.</returns>
    private static Exception? DisposeServices(ServiceProvider? serviceProvider)
    {
        try
        {
            if (serviceProvider is not null)
            {
                AsyncDisposal.Wait(serviceProvider);
            }

            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
