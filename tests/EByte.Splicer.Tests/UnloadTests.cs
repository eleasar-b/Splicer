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
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));

        var result = host.Unload("Greeter");

        Assert.Equal(["Shouter", "Greeter"], result.UnloadedPlugins);
        Assert.Empty(host.Plugins);
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", result.StillAlive));
        Assert.False(TestHost.IsAssemblyLoaded("Greeter"));
        Assert.False(TestHost.IsAssemblyLoaded("Greeter.Contracts"));
        Assert.False(TestHost.IsAssemblyLoaded("Shouter"));
    }

    /// <summary>Unloading a dependent leaves its dependency loaded.</summary>
    [Fact]
    public void Unloading_a_dependent_keeps_its_dependency()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        TestHost.Shout(host, "x");

        var result = host.Unload("Shouter");

        Assert.Equal(["Shouter"], result.UnloadedPlugins);
        Assert.True(host.IsLoaded("Greeter"));
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
        Assert.False(TestHost.IsAssemblyLoaded("Shouter"));
    }

    /// <summary>Plug-ins can be loaded and unloaded repeatedly.</summary>
    [Fact]
    public void Plugins_can_be_reloaded_after_unload()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();

        for (var round = 0; round < 3; round++)
        {
            host.LoadAll(sandbox.Root);
            Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));
            Assert.True(host.Unload("Greeter").WaitForCollection(TestHost.CollectionTimeout), $"Round {round}");
        }
    }

    /// <summary>A plug-in that leaks a reference is reported until the reference is gone.</summary>
    [Fact]
    public void Leaking_plugin_is_reported_as_still_alive()
    {
        using var sandbox = new PluginSandbox("Leaky");
        using var host = TestHost.Create();
        host.Load(sandbox["Leaky"]);

        try
        {
            var result = host.Unload("Leaky");

            Assert.False(result.WaitForCollection(TimeSpan.FromSeconds(1)));
            Assert.Equal(["Leaky"], result.StillAlive);

            HostEvents.ClearTick();
            Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
        }
        finally
        {
            HostEvents.ClearTick();
        }
    }
}
