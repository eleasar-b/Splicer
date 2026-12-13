using System.Reflection;
using System.Runtime.CompilerServices;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests;

/// <summary>Tests for the services that Splicer forwards between the host and the plug-ins' containers.</summary>
[Collection(SerialTests.Name)]
public sealed class ServiceForwardingTests
{
    /// <summary>A dependent that implements its dependency's contract does not see the dependency's implementation twice.</summary>
    [Fact]
    public void Each_implementation_appears_once()
    {
        using var sandbox = new PluginSandbox("Greeter", "LoudGreeter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);

        Assert.Equal("Hello, World! | HEY, WORLD!", TestHost.Shout(host, "World"));
    }

    /// <summary>With several host registrations of a type, the plug-in gets the last one, like in the host.</summary>
    [Fact]
    public void Several_host_registrations_resolve_like_in_the_host()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var provider = TestHost.CreateProvider(s => s
            .AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello"))
            .AddTransient<IGreetingPhrase>(_ => new GreetingPhrase("Hi")));
        var host = provider.GetRequiredService<PluginHost>();
        host.LoadAll(sandbox.Root);

        Assert.Equal("HI, WORLD!", TestHost.Shout(host, "World"));
    }

    /// <summary>A type with a scoped registration is not forwarded at all, instead of resolving the wrong one.</summary>
    [Fact]
    public void Types_with_scoped_registrations_are_not_forwarded()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var provider = TestHost.CreateProvider(s => s
            .AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello"))
            .AddScoped<IGreetingPhrase>(_ => new GreetingPhrase("Hi")));
        var host = provider.GetRequiredService<PluginHost>();

        var ex = Assert.Throws<PluginException>(() => host.Load(sandbox["Greeter"]));
        Assert.Contains("IGreetingPhrase", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A forwarded disposable transient belongs to the plug-in, not to the host's root provider.</summary>
    [Fact]
    public void Forwarded_transients_are_released_with_the_plugin()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var provider = TestHost.CreateProvider(s => s.AddTransient<IGreetingPhrase, DisposablePhrase>());
        var host = provider.GetRequiredService<PluginHost>();
        host.LoadAll(sandbox.Root);
        Assert.Equal("HOWDY, WORLD!", TestHost.Shout(host, "World"));

        Assert.True(host.Unload("Greeter").WaitForCollection(TestHost.CollectionTimeout));
        Assert.True(TestHost.CollectUntil(() => DisposablePhrase.LastCreated?.IsAlive == false), "The host still holds the transient.");
    }

    /// <summary>A handler for Removed that reads the extension list does not see the plug-in that is going away.</summary>
    [Fact]
    public void Removed_handler_does_not_see_the_unloading_plugin()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        var commands = host.GetExtensions<ICommand>();
        var seen = -1;
        commands.Changed += (_, e) => seen = e.Change == ExtensionChange.Removed ? commands.GetAll().Count : seen;

        var result = host.Unload("Shouter");

        Assert.Equal(0, seen);
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>The host cannot watch an extension point that a plug-in defines: it would keep the plug-in alive.</summary>
    [Fact]
    public void Host_cannot_watch_plugin_defined_extension_points()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = TestHost.Create();
        host.Load(sandbox["Greeter"]);

        var ex = Assert.Throws<TargetInvocationException>(() => WatchGreeters(host));
        Assert.IsType<ArgumentException>(ex.InnerException);
    }

    /// <summary>Disposing the host's container unloads the plug-ins; the host refuses to load afterwards.</summary>
    [Fact]
    public void Disposing_the_container_unloads_the_plugins()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        var provider = TestHost.CreateProvider(s => s.AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello")));
        var host = provider.GetRequiredService<PluginHost>();
        host.LoadAll(sandbox.Root);

        provider.Dispose();

        Assert.Empty(host.Plugins);
        Assert.Throws<ObjectDisposedException>(() => host.Load(sandbox["Greeter"]));
    }

    /// <summary>Calling AddSplicer twice registers one host and applies both configurations.</summary>
    [Fact]
    public void AddSplicer_twice_registers_one_host()
    {
        var services = new ServiceCollection();
        services.AddSplicer(o => o.SharedAssemblies.Add("First"));
        services.AddSplicer(o => o.SharedAssemblies.Add("Second"));

        Assert.Single(services, d => d.ServiceType == typeof(PluginHost));
        var options = (SplicerOptions)Assert.Single(services, d => d.ServiceType == typeof(SplicerOptions)).ImplementationInstance!;
        Assert.Equal(["First", "Second"], options.SharedAssemblies.Order());
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WatchGreeters(PluginHost host)
    {
        var greeterType = host.GetPluginServices("Greeter").GetRequiredService<PluginInfo>().Assembly!
            .GetTypes().Single(t => t.Name == "GreeterService").GetInterfaces().Single(i => i.Name == "IGreeter");
        typeof(PluginHost).GetMethod(nameof(PluginHost.GetExtensions))!.MakeGenericMethod(greeterType).Invoke(host, null);
    }
}
