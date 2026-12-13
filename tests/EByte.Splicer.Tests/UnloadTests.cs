using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests;

/// <summary>Tests that plug-ins really disappear from memory.</summary>
[Collection(SerialTests.Name)]
public sealed class UnloadTests
{
    /// <summary>Unloading a dependency unloads its dependents first, and all assemblies are freed.</summary>
    [Fact]
    public void Unloading_a_dependency_cascades_and_frees_all_assemblies()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));

        var unloadResult = pluginHost.Unload("Greeter");

        Assert.Equal(["Shouter", "Greeter"], unloadResult.UnloadedPlugins);
        Assert.Empty(pluginHost.Plugins);
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", unloadResult.StillAlive));
        Assert.False(TestHost.IsAssemblyLoaded("Greeter"));
        Assert.False(TestHost.IsAssemblyLoaded("Greeter.Contracts"));
        Assert.False(TestHost.IsAssemblyLoaded("Shouter"));
    }

    /// <summary>Unloading a dependent leaves its dependency loaded.</summary>
    [Fact]
    public void Unloading_a_dependent_keeps_its_dependency()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        TestHost.Shout(pluginHost, "x");

        var unloadResult = pluginHost.Unload("Shouter");

        Assert.Equal(["Shouter"], unloadResult.UnloadedPlugins);
        Assert.True(pluginHost.IsLoaded("Greeter"));
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        Assert.False(TestHost.IsAssemblyLoaded("Shouter"));
    }

    /// <summary>Plug-ins can be loaded and unloaded repeatedly.</summary>
    [Fact]
    public void Plugins_can_be_reloaded_after_unload()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();

        for (var round = 0; round < 3; round++)
        {
            pluginHost.LoadAll(pluginSandbox.Root);
            Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
            Assert.True(pluginHost.Unload("Greeter").WaitForCollection(TestHost.CollectionTimeout), $"Round {round}");
        }
    }

    /// <summary>A plug-in that leaks a reference is reported until the reference is gone.</summary>
    [Fact]
    public void Leaking_plugin_is_reported_as_still_alive()
    {
        using var pluginSandbox = new PluginSandbox("Leaky");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Leaky"]);

        try
        {
            var unloadResult = pluginHost.Unload("Leaky");

            Assert.False(unloadResult.WaitForCollection(TimeSpan.FromSeconds(1)));
            Assert.Equal(["Leaky"], unloadResult.StillAlive);

            HostEvents.ClearTick();
            Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
        }
        finally
        {
            HostEvents.ClearTick();
        }
    }
}
