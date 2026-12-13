using System.Runtime.CompilerServices;
using EByte.Splicer.Loading;
using EByte.Splicer.Services;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Lifecycle;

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
    /// <param name="unregister">Removes exactly this plug-in from the table again if starting fails.</param>
    /// <exception cref="PluginException">
    /// The plug-in could not be loaded or started. It carries no inner exception, because an
    /// exception from plug-in code would keep the plug-in in memory; the message contains the details.
    /// </exception>
    // NoInlining: locals holding plug-in types must not end up in the caller's stack frame,
    // otherwise they keep the load context alive.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public void Start(PluginDescriptor descriptor, List<LoadedPlugin> dependencies, Action<LoadedPlugin> register, Action<LoadedPlugin> unregister)
    {
        var context = new PluginLoadContext(descriptor, sharedAssemblies, dependencies.Select(d => d.Context).ToList());
        string? failure = null;
        var started = false;
        try
        {
            failure = TryStart(descriptor, dependencies, context, register, unregister);
            started = failure is null;
        }
        finally
        {
            if (!started)
            {
                context.Unload();
            }
        }

        if (failure is not null)
        {
            throw new PluginException(failure);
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
            result.AddStopError(plugin.Key, ex);
        }

        if (DisposeServices(plugin.Services) is { } error)
        {
            result.AddStopError(plugin.Key, error);
        }

        plugin.Context.Unload();
        result.Add(plugin.Key, new WeakReference(plugin.Context, trackResurrection: false));
    }

    /// <summary>Starts the plug-in and returns null, or rolls back and returns the error text.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private string? TryStart(
        PluginDescriptor descriptor,
        List<LoadedPlugin> dependencies,
        PluginLoadContext context,
        Action<LoadedPlugin> register,
        Action<LoadedPlugin> unregister)
    {
        IPlugin? instance = null;
        ServiceProvider? provider = null;
        LoadedPlugin? loaded = null;
        var started = false;
        try
        {
            instance = PluginActivator.Create(descriptor, context);
            provider = serviceBuilder.Build(descriptor, instance, dependencies, out var ownDescriptors, out var allDescriptors);
            loaded = new LoadedPlugin(descriptor, dependencies, context, instance, provider, ownDescriptors, allDescriptors);
            register(loaded);
            started = true;
            instance.OnStarted(provider);
            return null;
        }
        catch (Exception ex)
        {
            if (loaded is not null)
            {
                unregister(loaded);
            }

            // OnStarted may have started timers or threads halfway; give the plug-in the chance to stop them.
            if (started)
            {
                try
                {
                    instance!.OnStopping();
                }
                catch (Exception)
                {
                    // The start failure is what the caller needs to see.
                }
            }

            DisposeServices(provider);
            return ex is PluginException
                ? PluginError.Describe(ex, e => e.Message)
                : $"Plug-in '{descriptor.Key}' could not be loaded: {PluginError.Describe(ex, e => e.ToString())}";
        }
    }

    /// <summary>
    /// Disposes a plug-in's container. <see cref="IAsyncDisposable.DisposeAsync"/> also disposes
    /// services that only implement <see cref="IAsyncDisposable"/>; <c>Dispose</c> would throw there.
    /// </summary>
    /// <returns>The exception, or null.</returns>
    private static Exception? DisposeServices(ServiceProvider? provider)
    {
        try
        {
            if (provider is not null)
            {
                AsyncDisposal.Wait(provider);
            }

            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
