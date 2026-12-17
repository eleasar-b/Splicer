using System.Runtime.CompilerServices;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests;

/// <summary>Services the host makes for each plug-in, knowing which plug-in it is for.</summary>
[Collection(SerialTests.Name)]
public sealed class PluginServiceTests
{
    /// <summary>
    /// Each plug-in gets its own instance, made for its key and preferred over the host's service; the
    /// plug-in's container disposes it on unload, and nothing keeps the plug-in in memory.
    /// </summary>
    [Fact]
    public void Each_plugin_gets_its_own_instance_which_goes_with_it()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var serviceProvider = TestHost.CreateProvider(
            s => s.AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello")),
            o => o.AddPluginService<IGreetingPhrase>((hostServiceProvider, pluginInfo) =>
            {
                Assert.NotNull(hostServiceProvider.GetService<PluginHost>());
                return new PluginPhrase(pluginInfo.Key);
            }));
        var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
        pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal("HELLO FROM GREETER, WORLD!", TestHost.Shout(pluginHost, "World"));
        Assert.Equal("Hello from Shouter", PhraseOf(pluginHost, "Shouter"));
        // The host's own phrase, exposed too, is replaced, not added.
        Assert.Equal(1, PhraseCountOf(pluginHost, "Shouter"));
        PluginPhrase.Disposed.Clear();

        var unloadResult = pluginHost.Unload("Greeter");

        Assert.Equal(["Greeter", "Shouter"], PluginPhrase.Disposed.Order());
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", unloadResult.StillAlive));
    }

    /// <summary>A host without a container still gives the factory a service provider, an empty one.</summary>
    [Fact]
    public void Works_for_a_host_without_a_container()
    {
        using var pluginSandbox = new PluginSandbox("Formatting", "UpperCase");
        var splicerOptions = new SplicerOptions().AddPluginService<IGreetingPhrase>((hostServiceProvider, pluginInfo) =>
        {
            Assert.Null(hostServiceProvider.GetService<IGreetingPhrase>());
            return new PluginPhrase(pluginInfo.Key);
        });
        using var pluginHost = new PluginHost(splicerOptions);
        pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal("Hello from UpperCase", PhraseOf(pluginHost, "UpperCase"));
    }

    /// <summary>Counts a plug-in's phrases; NoInlining keeps its container out of the test's stack frame.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int PhraseCountOf(PluginHost pluginHost, string pluginKey)
    {
        return pluginHost.GetPluginServices(pluginKey).GetServices<IGreetingPhrase>().Count();
    }

    /// <summary>Reads a plug-in's phrase; NoInlining keeps its container out of the test's stack frame.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string PhraseOf(PluginHost pluginHost, string pluginKey)
    {
        return pluginHost.GetPluginServices(pluginKey).GetRequiredService<IGreetingPhrase>().Phrase;
    }
}
