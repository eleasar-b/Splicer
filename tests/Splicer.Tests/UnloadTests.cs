using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Samples.HostContracts;

namespace Splicer.Tests;

// Tests, die GC und statische Events beobachten, dürfen nicht parallel laufen.
[CollectionDefinition(nameof(UnloadTests), DisableParallelization = true)]
public sealed class UnloadCollection;

[Collection(nameof(UnloadTests))]
public sealed class UnloadTests
{
    private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

    // Hilfsmethoden mit NoInlining, damit keine Referenz auf Plug-in-Objekte im Stack-Frame des Tests bleibt.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Shout(PluginHost host, string input) => host.GetService<ICommand>()!.Execute(input);

    private static bool AnyAssemblyNamed(string name)
        => AssemblyLoadContext.All.SelectMany(c => c.Assemblies).Any(a => a.GetName().Name == name);

    [Fact]
    public void Plugin_uses_interface_of_other_plugin_directly()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = new PluginHost();

        host.LoadAll(sandbox.Root);

        Assert.Equal("HALLO, WELT!", Shout(host, "Welt"));
    }

    [Fact]
    public void Contract_assembly_exists_only_once_in_the_exporting_context()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = new PluginHost();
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
        using var host = new PluginHost();
        host.LoadAll(sandbox.Root);
        Assert.Equal("HALLO, WELT!", Shout(host, "Welt"));

        var result = host.Unload("Greeter");

        Assert.Equal(["Shouter", "Greeter"], result.UnloadedPlugins);
        Assert.Empty(host.LoadedPlugins);
        Assert.True(result.WaitForCollection(s_timeout), "Noch im Speicher: " + string.Join(", ", result.StillAlive));
        Assert.False(AnyAssemblyNamed("Greeter"));
        Assert.False(AnyAssemblyNamed("Greeter.Contracts"));
        Assert.False(AnyAssemblyNamed("Shouter"));
    }

    [Fact]
    public void Unloading_a_dependent_keeps_its_dependency()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = new PluginHost();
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
        using var host = new PluginHost();

        for (var round = 0; round < 3; round++)
        {
            host.LoadAll(sandbox.Root);
            Assert.Equal("HALLO, WELT!", Shout(host, "Welt"));
            Assert.True(host.Unload("Greeter").WaitForCollection(s_timeout), $"Runde {round}");
        }
    }

    [Fact]
    public void Plugin_files_are_not_locked_while_loaded()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = new PluginHost();
        host.Load(sandbox["Greeter"]);

        File.Delete(Path.Combine(sandbox["Greeter"], "Greeter.dll"));
    }

    [Fact]
    public void Loading_fails_when_dependency_is_missing()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = new PluginHost();

        var ex = Assert.Throws<PluginException>(() => host.Load(sandbox["Shouter"]));
        Assert.Contains("Greeter", ex.Message);
    }

    [Fact]
    public void Leaking_plugin_is_reported_as_still_alive()
    {
        using var sandbox = new PluginSandbox("Leaky");
        using var host = new PluginHost();
        host.Load(sandbox["Leaky"]);

        var result = host.Unload("Leaky");

        Assert.False(result.WaitForCollection(TimeSpan.FromSeconds(1)));
        Assert.Equal(["Leaky"], result.StillAlive);

        // Sobald die vergessene Event-Registrierung weg ist, verschwindet auch das Plug-in.
        ClearHostEvents();
        Assert.True(result.WaitForCollection(s_timeout));
    }

    private static void ClearHostEvents()
    {
        var field = typeof(HostEvents).GetField("Tick", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        field.SetValue(null, null);
    }
}
