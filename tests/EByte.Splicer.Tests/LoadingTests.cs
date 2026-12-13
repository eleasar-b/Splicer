using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests;

/// <summary>Tests for loading plug-ins and connecting them.</summary>
[Collection(SerialTests.Name)]
public sealed class LoadingTests
{
    /// <summary>A plug-in calls another plug-in's interface directly.</summary>
    [Fact]
    public void Plugin_uses_interface_of_other_plugin_directly()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();

        pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
    }

    /// <summary>The contract assembly is loaded once, by the plug-in that exports it.</summary>
    [Fact]
    public void Contract_assembly_exists_only_once_in_the_exporting_context()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        TestHost.Shout(pluginHost, "x");

        var owners = AssemblyLoadContext.All
            .Where(c => c.Assemblies.Any(a => a.GetName().Name == "Greeter.Contracts"))
            .Select(c => c.Name)
            .ToList();

        Assert.Equal(["Splicer:Greeter"], owners);
    }

    /// <summary>LoadAll loads dependencies first and reports the load order.</summary>
    [Fact]
    public void LoadAll_loads_dependencies_first()
    {
        using var pluginSandbox = new PluginSandbox("Shouter", "Greeter");
        using var pluginHost = TestHost.Create();

        var loaded = pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal(["Greeter", "Shouter"], loaded.Select(p => p.Key));
        Assert.Equal(["Greeter", "Shouter"], pluginHost.Plugins.Select(p => p.Key));
    }

    /// <summary>Loading a plug-in whose dependency is not loaded fails with a clear message.</summary>
    [Fact]
    public void Loading_fails_when_dependency_is_missing()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => pluginHost.Load(pluginSandbox["Shouter"]));
        Assert.Contains("Greeter.Contracts", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Plug-in DLLs can be deleted or replaced while the plug-in is loaded.</summary>
    [Fact]
    public void Plugin_files_are_not_locked_while_loaded()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Greeter"]);

        // Loaded from memory, not mapped from the file. Only Windows would refuse the delete otherwise.
        Assert.Equal("", MainAssemblyLocation(pluginHost, "Greeter"));
        File.Delete(Path.Combine(pluginSandbox["Greeter"], "Greeter.dll"));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string MainAssemblyLocation(PluginHost pluginHost, string pluginKey)
    {
        return pluginHost.GetPluginServices(pluginKey).GetRequiredService<PluginInfo>().Assembly!.Location;
    }

    /// <summary>The host raises events when plug-ins are loaded and unloaded.</summary>
    [Fact]
    public void Host_raises_load_and_unload_events()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        var events = new List<string>();
        pluginHost.PluginLoaded += (_, e) => events.Add("loaded " + e.Plugin.Key);
        pluginHost.PluginUnloading += (_, e) => events.Add("unloading " + e.Plugin.Key);
        pluginHost.PluginUnloaded += (_, e) => events.Add("unloaded " + e.Plugin.Key);

        pluginHost.LoadAll(pluginSandbox.Root);
        pluginHost.Unload("Greeter");

        Assert.Equal(
            ["loaded Greeter", "loaded Shouter", "unloading Shouter", "unloaded Shouter", "unloading Greeter", "unloaded Greeter"],
            events);
    }
}
