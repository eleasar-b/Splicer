using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests;

/// <summary>Tests for the per-plug-in Microsoft DI containers.</summary>
[Collection(SerialTests.Name)]
public sealed class DependencyInjectionTests
{
    /// <summary>Host services are injected into plug-in services.</summary>
    [Fact]
    public void Host_services_are_injected_into_plugins()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create(phrase: "Hi");
        pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal("HI, WORLD!", TestHost.Shout(pluginHost, "World"));
    }

    /// <summary>Open generic host services such as ILogger&lt;T&gt; work and do not block unloading.</summary>
    [Fact]
    public void Host_logger_is_injected_and_plugin_still_unloads()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        TestHost.Shout(pluginHost, "x"); // GreeterService gets an ILogger<GreeterService>

        Assert.True(pluginHost.Unload("Greeter").WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A missing host service is reported when the plug-in loads, not when it is first used.</summary>
    [Fact]
    public void Loading_fails_when_a_host_service_is_missing()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = new PluginHost();

        var ex = Assert.Throws<PluginException>(() => pluginHost.Load(pluginSandbox["Greeter"]));
        Assert.Contains("IGreetingPhrase", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A plug-in's disposable services are disposed when it is unloaded.</summary>
    [Fact]
    public void Plugin_container_is_disposed_on_unload()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        TestHost.Shout(pluginHost, "x");
        var before = HostEvents.DisposedServices;

        pluginHost.Unload("Greeter");

        Assert.Equal(before + 1, HostEvents.DisposedServices);
    }

    /// <summary>Unloading a consumer must not dispose services that belong to its dependency.</summary>
    [Fact]
    public void Unloading_a_dependent_does_not_dispose_the_dependencys_services()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        TestHost.Shout(pluginHost, "x");
        var before = HostEvents.DisposedServices;

        pluginHost.Unload("Shouter");

        Assert.Equal(before, HostEvents.DisposedServices);
    }
}
