namespace EByte.Splicer.Tests;

/// <summary>Tests for loading plug-ins in phases with <see cref="PluginHost.LoadAll(string, Func{PluginDescriptor, bool})"/>.</summary>
[Collection(SerialTests.Name)]
public sealed class LoadPhaseTests
{
    /// <summary>A filtered call loads only what the filter accepts; a later call loads the rest on top of it.</summary>
    [Fact]
    public void Second_phase_depends_on_plugin_from_first_phase()
    {
        using var pluginSandbox = new PluginSandbox("Shouter", "Greeter");
        using var pluginHost = TestHost.Create();

        var firstPhase = pluginHost.LoadAll(pluginSandbox.Root, d => d.Key == "Greeter");
        var secondPhase = pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal(["Greeter"], firstPhase.Select(p => p.Key));
        Assert.Equal(["Shouter"], secondPhase.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
    }

    /// <summary>Folders that are already loaded are skipped, even if the filter accepts them.</summary>
    [Fact]
    public void Loaded_folders_are_skipped_on_later_calls()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root, d => d.Key == "Greeter");

        var loaded = pluginHost.LoadAll(pluginSandbox.Root, _ => true);
        var again = pluginHost.LoadAll(pluginSandbox.Root, _ => true);

        Assert.Equal(["Shouter"], loaded.Select(p => p.Key));
        Assert.Empty(again);
        Assert.Equal(["Greeter", "Shouter"], pluginHost.Plugins.Select(p => p.Key));
    }

    /// <summary>A plug-in whose dependency the filter rejected fails, and the message names the filter.</summary>
    [Fact]
    public void Dependency_rejected_by_the_filter_is_missing()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => pluginHost.LoadAll(pluginSandbox.Root, d => d.Key == "Shouter"));

        Assert.Contains("'Greeter', which the filter of this LoadAll call rejected", ex.Message, StringComparison.Ordinal);
        Assert.Empty(ex.Loaded);
        Assert.Empty(pluginHost.Plugins);
    }

    /// <summary>A folder that cannot be read is skipped by a filtered call and reported by a call without a filter.</summary>
    [Fact]
    public void Unreadable_folder_is_reported_only_without_a_filter()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        var broken = Directory.CreateDirectory(pluginSandbox["Broken"]).FullName;
        File.WriteAllBytes(Path.Combine(broken, "Broken.dll"), [1, 2, 3]);
        using var pluginHost = TestHost.Create();

        var loaded = pluginHost.LoadAll(pluginSandbox.Root, _ => true);
        var ex = Assert.Throws<PluginException>(() => pluginHost.LoadAll(pluginSandbox.Root));

        Assert.Equal(["Greeter"], loaded.Select(p => p.Key));
        Assert.Contains("Broken", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Plug-ins loaded in different phases unload together and leave memory.</summary>
    [Fact]
    public void Plugins_from_both_phases_unload_completely()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root, d => d.Key == "Greeter");
        pluginHost.LoadAll(pluginSandbox.Root);
        TestHost.Shout(pluginHost, "x");

        var unloadResult = pluginHost.Unload("Greeter");

        Assert.Equal(["Shouter", "Greeter"], unloadResult.UnloadedPlugins);
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", unloadResult.StillAlive));
    }
}
