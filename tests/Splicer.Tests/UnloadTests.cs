using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;

namespace Splicer.Tests;

// Tests that observe the GC and static events must not run in parallel.
[CollectionDefinition(nameof(UnloadTests), DisableParallelization = true)]
public sealed class UnloadCollection;

[Collection(nameof(UnloadTests))]
public sealed class UnloadTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    // Helpers use NoInlining so that no reference to plug-in objects stays in the test's stack frame.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Shout(PluginHost host, string input) => host.GetService<ICommand>()!.Execute(input);

    private sealed record Phrase(string Value) : IGreetingPhrase
    {
        string IGreetingPhrase.Phrase => Value;
    }

    /// <summary>A host built the way an application would do it: through Microsoft DI.</summary>
    private static PluginHost CreateHost(string phrase = "Hello")
    {
        var services = new ServiceCollection();
        services.AddSingleton<IGreetingPhrase>(new Phrase(phrase));
        services.AddSplicer(o => o.SharedAssemblies.Add("Samples.HostContracts"));
        return services.BuildServiceProvider().GetRequiredService<PluginHost>();
    }

    private static bool AnyAssemblyNamed(string name)
        => AssemblyLoadContext.All.SelectMany(c => c.Assemblies).Any(a => a.GetName().Name == name);

    [Fact]
    public void Plugin_uses_interface_of_other_plugin_directly()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost();

        host.LoadAll(sandbox.Root);

        Assert.Equal("HELLO, WORLD!", Shout(host, "World"));
    }

    [Fact]
    public void Host_services_are_injected_into_plugins()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost(phrase: "Hi");
        host.LoadAll(sandbox.Root);

        Assert.Equal("HI, WORLD!", Shout(host, "World"));
    }

    [Fact]
    public void Loading_fails_when_a_host_service_is_missing()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = new PluginHost();

        var ex = Assert.Throws<PluginException>(() => host.Load(sandbox["Greeter"]));
        Assert.Contains("IGreetingPhrase", ex.Message);
    }

    [Fact]
    public void Plugin_container_is_disposed_on_unload()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost();
        host.LoadAll(sandbox.Root);
        Shout(host, "x");
        var before = HostEvents.DisposedServices;

        host.Unload("Greeter");

        Assert.Equal(before + 1, HostEvents.DisposedServices);
    }

    [Fact]
    public void Unloading_a_dependent_does_not_dispose_the_dependencys_services()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost();
        host.LoadAll(sandbox.Root);
        Shout(host, "x");
        var before = HostEvents.DisposedServices;

        host.Unload("Shouter");

        Assert.Equal(before, HostEvents.DisposedServices);
    }

    [Fact]
    public void Contract_assembly_exists_only_once_in_the_exporting_context()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost();
        host.LoadAll(sandbox.Root);
        Shout(host, "x");

        var owners = AssemblyLoadContext.All
            .Where(c => c.Assemblies.Any(a => a.GetName().Name == "Greeter.Contracts"))
            .Select(c => c.Name)
            .ToList();

        Assert.Equal(["Splicer:Greeter"], owners);
    }

    [Fact]
    public void Unloading_a_dependency_cascades_and_frees_all_assemblies()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost();
        host.LoadAll(sandbox.Root);
        Assert.Equal("HELLO, WORLD!", Shout(host, "World"));

        var result = host.Unload("Greeter");

        Assert.Equal(["Shouter", "Greeter"], result.UnloadedPlugins);
        Assert.Empty(host.LoadedPlugins);
        Assert.True(result.WaitForCollection(s_timeout), "Still in memory: " + string.Join(", ", result.StillAlive));
        Assert.False(AnyAssemblyNamed("Greeter"));
        Assert.False(AnyAssemblyNamed("Greeter.Contracts"));
        Assert.False(AnyAssemblyNamed("Shouter"));
    }

    [Fact]
    public void Unloading_a_dependent_keeps_its_dependency()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost();
        host.LoadAll(sandbox.Root);
        Shout(host, "x");

        var result = host.Unload("Shouter");

        Assert.Equal(["Shouter"], result.UnloadedPlugins);
        Assert.True(host.IsLoaded("Greeter"));
        Assert.True(result.WaitForCollection(s_timeout));
        Assert.False(AnyAssemblyNamed("Shouter"));
    }

    [Fact]
    public void Plugins_can_be_reloaded_after_unload()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost();

        for (var round = 0; round < 3; round++)
        {
            host.LoadAll(sandbox.Root);
            Assert.Equal("HELLO, WORLD!", Shout(host, "World"));
            Assert.True(host.Unload("Greeter").WaitForCollection(s_timeout), $"Round {round}");
        }
    }

    [Fact]
    public void Plugin_files_are_not_locked_while_loaded()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = CreateHost();
        host.Load(sandbox["Greeter"]);

        File.Delete(Path.Combine(sandbox["Greeter"], "Greeter.dll"));
    }

    [Fact]
    public void Loading_fails_when_dependency_is_missing()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = CreateHost();

        var ex = Assert.Throws<PluginException>(() => host.Load(sandbox["Shouter"]));
        Assert.Contains("Greeter", ex.Message);
    }

    [Fact]
    public void Leaking_plugin_is_reported_as_still_alive()
    {
        using var sandbox = new PluginSandbox("Leaky");
        using var host = CreateHost();
        host.Load(sandbox["Leaky"]);

        var result = host.Unload("Leaky");

        Assert.False(result.WaitForCollection(TimeSpan.FromSeconds(1)));
        Assert.Equal(["Leaky"], result.StillAlive);

        // Once the forgotten event subscription is gone, the plug-in is collected too.
        ClearHostEvents();
        Assert.True(result.WaitForCollection(s_timeout));
    }

    private static void ClearHostEvents()
    {
        var field = typeof(HostEvents).GetField("Tick", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        field.SetValue(null, null);
    }
}
