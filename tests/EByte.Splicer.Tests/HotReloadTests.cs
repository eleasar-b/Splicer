
namespace EByte.Splicer.Tests;

/// <summary>Tests for <see cref="PluginHost.Reload"/> and <see cref="PluginWatcher"/>.</summary>
[Collection(SerialTests.Name)]
public sealed class HotReloadTests
{
    private static readonly TimeSpan _eventTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Reloading a plug-in also reloads its dependents, and the old generation is collected.</summary>
    [Fact]
    public void Reload_replaces_plugin_and_dependents()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        TestHost.Shout(pluginHost, "x");

        var reloadResult = pluginHost.Reload("Greeter");

        Assert.Equal(["Shouter", "Greeter"], reloadResult.Unloaded.UnloadedPlugins);
        Assert.Equal(["Greeter", "Shouter"], reloadResult.Loaded.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
        Assert.True(reloadResult.Unloaded.WaitForCollection(TestHost.CollectionTimeout), "Old generation still in memory");
    }

    /// <summary>A broken file is detected before anything is unloaded.</summary>
    [Fact]
    public void Reload_with_broken_file_keeps_the_running_version()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        Corrupt(pluginSandbox, "Greeter");

        Assert.Throws<PluginException>(() => pluginHost.Reload("Greeter"));

        Assert.Equal(["Greeter", "Shouter"], pluginHost.Plugins.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
    }

    /// <summary>Replacing a DLL makes the watcher reload the plug-in and its dependents.</summary>
    [Fact]
    public async Task Watcher_reloads_when_a_dll_is_replaced()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, TimeSpan.FromMilliseconds(200));
        var reloaded = NextEvent.Of<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);

        var dll = Path.Combine(pluginSandbox["Greeter"], "Greeter.dll");
        await File.WriteAllBytesAsync(dll, await File.ReadAllBytesAsync(dll));
        var pluginReloadedEventArgs = await reloaded.WaitAsync(_eventTimeout);

        Assert.Equal(["Greeter", "Shouter"], pluginReloadedEventArgs.Loaded.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
        Assert.True(pluginReloadedEventArgs.Unloaded!.WaitForCollection(TestHost.CollectionTimeout), "Old generation still in memory");
    }

    /// <summary>A new folder is loaded and a removed folder is unloaded.</summary>
    [Fact]
    public async Task Watcher_loads_new_folders_and_unloads_removed_ones()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var sourcePluginSandbox = new PluginSandbox("Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, TimeSpan.FromMilliseconds(200));

        var loaded = NextEvent.Of<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);
        CopyFolder(sourcePluginSandbox["Shouter"], pluginSandbox["Shouter"]);
        Assert.Equal(["Shouter"], (await loaded.WaitAsync(_eventTimeout)).Loaded.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));

        var unloaded = NextEvent.Of<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);
        Directory.Delete(pluginSandbox["Shouter"], recursive: true);
        var pluginReloadedEventArgs = await unloaded.WaitAsync(_eventTimeout);

        Assert.Equal(["Shouter"], pluginReloadedEventArgs.Unloaded!.UnloadedPlugins);
        Assert.False(pluginHost.IsLoaded("Shouter"));
        Assert.True(pluginReloadedEventArgs.Unloaded.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A broken DLL is reported and the running version stays.</summary>
    [Fact]
    public async Task Watcher_reports_a_broken_dll_and_keeps_the_running_version()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, TimeSpan.FromMilliseconds(100));
        var failed = NextEvent.Of<PluginReloadFailedEventArgs>(h => pluginWatcher.ReloadFailed += h);

        Corrupt(pluginSandbox, "Greeter");
        var pluginReloadFailedEventArgs = await failed.WaitAsync(_eventTimeout);

        Assert.Equal(pluginSandbox["Greeter"], pluginReloadFailedEventArgs.Directory);
        Assert.IsType<PluginException>(pluginReloadFailedEventArgs.Error);
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
    }

    /// <summary>Paths with trailing separators still identify the plug-in's folder.</summary>
    [Fact]
    public async Task Watcher_matches_folders_written_differently()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Greeter"] + Path.DirectorySeparatorChar);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root + Path.DirectorySeparatorChar, TimeSpan.FromMilliseconds(200));
        var reloaded = NextEvent.Of<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);

        var dll = Path.Combine(pluginSandbox["Greeter"], "Greeter.dll");
        await File.WriteAllBytesAsync(dll, await File.ReadAllBytesAsync(dll));
        var pluginReloadedEventArgs = await reloaded.WaitAsync(_eventTimeout);

        Assert.NotNull(pluginReloadedEventArgs.Unloaded);
        Assert.Equal(["Greeter"], pluginReloadedEventArgs.Loaded.Select(p => p.Key));
    }

    /// <summary>A plug-in that writes data files into its folder does not reload itself.</summary>
    [Fact]
    public async Task Watcher_ignores_data_files()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Greeter"]);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, TimeSpan.FromMilliseconds(100));
        var reloaded = NextEvent.Of<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);

        await File.WriteAllTextAsync(Path.Combine(pluginSandbox["Greeter"], "settings.json"), "{}");
        await Task.Delay(1000);

        Assert.False(reloaded.IsCompleted);
    }

    /// <summary>A host event handler that throws during a watcher reload does not end the process.</summary>
    [Fact]
    public async Task Watcher_survives_throwing_host_handlers()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Greeter"]);
        pluginHost.PluginLoaded += (_, _) => throw new InvalidOperationException("handler failed");
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, TimeSpan.FromMilliseconds(100));
        var reloaded = NextEvent.Of<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);

        var dll = Path.Combine(pluginSandbox["Greeter"], "Greeter.dll");
        await File.WriteAllBytesAsync(dll, await File.ReadAllBytesAsync(dll));

        Assert.Equal(["Greeter"], (await reloaded.WaitAsync(_eventTimeout)).Loaded.Select(p => p.Key));
    }

    private static void Corrupt(PluginSandbox pluginSandbox, string plugin)
    {
        File.WriteAllBytes(Path.Combine(pluginSandbox[plugin], plugin + ".dll"), [0x4D, 0x5A, 0x00, 0x01]);
    }

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }
    }
}
