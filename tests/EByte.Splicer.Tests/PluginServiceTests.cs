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
        PluginPhrase.Disposed.Clear();

        var unloadResult = pluginHost.Unload("Greeter");

        Assert.Equal(["Greeter", "Shouter"], PluginPhrase.Disposed.Order());
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", unloadResult.StillAlive));
    }

    /// <summary>Reads a plug-in's phrase; NoInlining keeps its container out of the test's stack frame.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string PhraseOf(PluginHost pluginHost, string pluginKey)
    {
        return pluginHost.GetPluginServices(pluginKey).GetRequiredService<IGreetingPhrase>().Phrase;
    }
}
