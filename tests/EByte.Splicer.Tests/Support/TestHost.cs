using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace EByte.Splicer.Tests.Support;

/// <summary>Helpers that set up a host the way an application would.</summary>
internal static class TestHost
{
    /// <summary>The time a test waits for plug-ins to be collected.</summary>
    public static readonly TimeSpan CollectionTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Creates a host through Microsoft DI, with a greeting phrase and logging exposed.</summary>
    /// <param name="phrase">The greeting phrase the host provides.</param>
    /// <returns>The plug-in host.</returns>
    public static PluginHost Create(string phrase = "Hello")
    {
        return CreateProvider(s => s.AddSingleton<IGreetingPhrase>(new GreetingPhrase(phrase))).GetRequiredService<PluginHost>();
    }

    /// <summary>Creates a host's service provider with logging exposed and Splicer registered.</summary>
    /// <param name="configure">Adds the host's own services.</param>
    /// <param name="options">Further Splicer options.</param>
    /// <returns>The host's service provider.</returns>
    public static ServiceProvider CreateProvider(Action<IServiceCollection> configure, Action<SplicerOptions>? options = null)
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddLogging();
        configure(serviceCollection);
        serviceCollection.AddSplicer(o =>
        {
            o.ExposeHostService<ILoggerFactory>()
                .ExposeHostService(typeof(ILogger<>))
                .SharedAssemblies.Add("HostContracts");
            options?.Invoke(o);
        });
        return serviceCollection.BuildServiceProvider();
    }

    /// <summary>Runs garbage collections until the condition holds or the collection timeout expires.</summary>
    /// <param name="condition">The condition.</param>
    /// <returns>True if the condition holds.</returns>
    public static bool CollectUntil(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow + CollectionTimeout;
        while (!condition())
        {
            if (DateTime.UtcNow >= deadline)
            {
                return false;
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            Thread.Sleep(10);
        }

        return true;
    }

    /// <summary>
    /// Runs the Shouter plug-in's command. NoInlining keeps plug-in objects out of the caller's stack frame.
    /// </summary>
    /// <param name="pluginHost">The host.</param>
    /// <param name="input">The input text.</param>
    /// <returns>The command's output.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static string Shout(PluginHost pluginHost, string input)
    {
        return pluginHost.GetService<ICommand>()!.Execute(input);
    }

    /// <summary>Checks whether any load context still holds an assembly with the given name.</summary>
    /// <param name="name">The assembly name.</param>
    /// <returns>True if the assembly is loaded somewhere.</returns>
    public static bool IsAssemblyLoaded(string name)
    {
        return AssemblyLoadContext.All.SelectMany(c => c.Assemblies).Any(a => a.GetName().Name == name);
    }
}
