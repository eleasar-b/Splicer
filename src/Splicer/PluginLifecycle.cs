using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;

namespace Splicer;

/// <summary>Starts a single plug-in in a new load context and stops it again.</summary>
/// <param name="sharedAssemblies">Assembly names shared by host and plug-ins.</param>
/// <param name="serviceBuilder">Builds each plug-in's container.</param>
internal sealed class PluginLifecycle(IReadOnlySet<string> sharedAssemblies, PluginServiceBuilder serviceBuilder)
{
    /// <summary>Loads, configures and starts a plug-in.</summary>
    /// <param name="descriptor">The plug-in.</param>
    /// <param name="dependencies">The loaded plug-ins it depends on.</param>
    /// <param name="register">
    /// Adds the plug-in to the host's table. Called before <see cref="IPlugin.OnStarted"/>, so the
    /// plug-in can already be found while it starts.
    /// </param>
    /// <param name="unregister">Removes the plug-in again if starting fails.</param>
    /// <exception cref="PluginException">The plug-in could not be loaded or started.</exception>
    // NoInlining: locals holding plug-in types must not end up in the caller's stack frame,
    // otherwise they keep the load context alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Start(PluginDescriptor descriptor, List<LoadedPlugin> dependencies, Action<LoadedPlugin> register, Action<string> unregister)
    {
        var context = new PluginLoadContext(descriptor, sharedAssemblies, dependencies.Select(d => d.Context).ToList());
        ServiceProvider? provider = null;
        try
        {
            var instance = PluginActivator.Create(descriptor, context);
            provider = serviceBuilder.Build(descriptor, instance, dependencies, out var ownDescriptors);

            register(new LoadedPlugin(descriptor, dependencies, context, instance, provider, ownDescriptors));
            instance.OnStarted(provider);
        }
        catch (Exception ex)
        {
            unregister(descriptor.Id);
            provider?.Dispose();
            context.Unload();
            throw ex as PluginException
                ?? new PluginException($"Plug-in '{descriptor.Id}' could not be loaded: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Stops a plug-in, disposes its container and unloads its load context. Exceptions are
    /// recorded in <paramref name="result"/>; the plug-in is unloaded anyway.
    /// </summary>
    /// <param name="plugin">The plug-in, already removed from the host's table.</param>
    /// <param name="result">Receives the load context and any errors.</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Stop(LoadedPlugin plugin, UnloadResult result)
    {
        try
        {
            plugin.Instance.OnStopping();
        }
        catch (Exception ex)
        {
            result.AddStopError(plugin.Id, ex);
        }

        try
        {
            plugin.Services.Dispose();
        }
        catch (Exception ex)
        {
            result.AddStopError(plugin.Id, ex);
        }

        plugin.Context.Unload();
        result.Add(plugin.Id, new WeakReference(plugin.Context, trackResurrection: false));
    }
}
