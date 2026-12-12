namespace Splicer.Tests;

/// <summary>Tests for <see cref="PluginHost.Reload"/> and <see cref="PluginWatcher"/>.</summary>
[Collection(SerialTests.Name)]
public sealed class HotReloadTests
{
    private static readonly TimeSpan s_eventTimeout = TimeSpan.FromSeconds(15);

    /// <summary>Reloading a plug-in also reloads its dependents, and the old generation is collected.</summary>
    [Fact]
    public void Reload_replaces_plugin_and_dependents()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        TestHost.Shout(host, "x");

        var result = host.Reload("Greeter");

        Assert.Equal(["Shouter", "Greeter"], result.Unloaded.UnloadedPlugins);
        Assert.Equal(["Greeter", "Shouter"], result.Loaded.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));
        Assert.True(result.Unloaded.WaitForCollection(TestHost.CollectionTimeout), "Old generation still in memory");
    }

    /// <summary>A broken file is detected before anything is unloaded.</summary>
    [Fact]
    public void Reload_with_broken_file_keeps_the_running_version()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        Corrupt(sandbox, "Greeter");

        Assert.Throws<PluginException>(() => host.Reload("Greeter"));

        Assert.Equal(["Greeter", "Shouter"], host.Plugins.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));
    }

    /// <summary>Replacing a DLL makes the watcher reload the plug-in and its dependents.</summary>
    [Fact]
    public async Task Watcher_reloads_when_a_dll_is_replaced()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        using var watcher = new PluginWatcher(host, sandbox.Root, TimeSpan.FromMilliseconds(200));
        var reloaded = Next<PluginReloadedEventArgs>(h => watcher.Reloaded += h);

        var dll = Path.Combine(sandbox["Greeter"], "Greeter.dll");
        await File.WriteAllBytesAsync(dll, await File.ReadAllBytesAsync(dll));
        var args = await reloaded.WaitAsync(s_eventTimeout);

        Assert.Equal(["Greeter", "Shouter"], args.Loaded.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));
        Assert.True(args.Unloaded!.WaitForCollection(TestHost.CollectionTimeout), "Old generation still in memory");
    }

    /// <summary>A new folder is loaded and a removed folder is unloaded.</summary>
    [Fact]
    public async Task Watcher_loads_new_folders_and_unloads_removed_ones()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var source = new PluginSandbox("Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        using var watcher = new PluginWatcher(host, sandbox.Root, TimeSpan.FromMilliseconds(200));

        var loaded = Next<PluginReloadedEventArgs>(h => watcher.Reloaded += h);
        CopyFolder(source["Shouter"], sandbox["Shouter"]);
        Assert.Equal(["Shouter"], (await loaded.WaitAsync(s_eventTimeout)).Loaded.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));

        var unloaded = Next<PluginReloadedEventArgs>(h => watcher.Reloaded += h);
        Directory.Delete(sandbox["Shouter"], recursive: true);
        var args = await unloaded.WaitAsync(s_eventTimeout);

        Assert.Equal(["Shouter"], args.Unloaded!.UnloadedPlugins);
        Assert.False(host.IsLoaded("Shouter"));
        Assert.True(args.Unloaded.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A broken DLL is reported and the running version stays.</summary>
    [Fact]
    public async Task Watcher_reports_a_broken_dll_and_keeps_the_running_version()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        using var watcher = new PluginWatcher(host, sandbox.Root, TimeSpan.FromMilliseconds(100));
        var failed = Next<PluginReloadFailedEventArgs>(h => watcher.ReloadFailed += h);

        Corrupt(sandbox, "Greeter");
        var args = await failed.WaitAsync(s_eventTimeout);

        Assert.Equal(sandbox["Greeter"], args.Directory);
        Assert.IsType<PluginException>(args.Error);
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));
    }

    /// <summary>Paths with trailing separators still identify the plug-in's folder.</summary>
    [Fact]
    public async Task Watcher_matches_folders_written_differently()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = TestHost.Create();
        host.Load(sandbox["Greeter"] + Path.DirectorySeparatorChar);
        using var watcher = new PluginWatcher(host, sandbox.Root + Path.DirectorySeparatorChar, TimeSpan.FromMilliseconds(200));
        var reloaded = Next<PluginReloadedEventArgs>(h => watcher.Reloaded += h);

        var dll = Path.Combine(sandbox["Greeter"], "Greeter.dll");
        await File.WriteAllBytesAsync(dll, await File.ReadAllBytesAsync(dll));
        var args = await reloaded.WaitAsync(s_eventTimeout);

        Assert.NotNull(args.Unloaded);
        Assert.Equal(["Greeter"], args.Loaded.Select(p => p.Key));
    }

    /// <summary>A plug-in that writes data files into its folder does not reload itself.</summary>
    [Fact]
    public async Task Watcher_ignores_data_files()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = TestHost.Create();
        host.Load(sandbox["Greeter"]);
        using var watcher = new PluginWatcher(host, sandbox.Root, TimeSpan.FromMilliseconds(100));
        var reloaded = Next<PluginReloadedEventArgs>(h => watcher.Reloaded += h);

        await File.WriteAllTextAsync(Path.Combine(sandbox["Greeter"], "settings.json"), "{}");
        await Task.Delay(1000);

        Assert.False(reloaded.IsCompleted);
    }

    /// <summary>A host event handler that throws during a watcher reload does not end the process.</summary>
    [Fact]
    public async Task Watcher_survives_throwing_host_handlers()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = TestHost.Create();
        host.Load(sandbox["Greeter"]);
        host.PluginLoaded += (_, _) => throw new InvalidOperationException("handler failed");
        using var watcher = new PluginWatcher(host, sandbox.Root, TimeSpan.FromMilliseconds(100));
        var reloaded = Next<PluginReloadedEventArgs>(h => watcher.Reloaded += h);

        var dll = Path.Combine(sandbox["Greeter"], "Greeter.dll");
        await File.WriteAllBytesAsync(dll, await File.ReadAllBytesAsync(dll));

        Assert.Equal(["Greeter"], (await reloaded.WaitAsync(s_eventTimeout)).Loaded.Select(p => p.Key));
    }

    private static Task<T> Next<T>(Action<EventHandler<T>> subscribe)
    {
        var next = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        subscribe((_, e) => next.TrySetResult(e));
        return next.Task;
    }

    private static void Corrupt(PluginSandbox sandbox, string plugin)
        => File.WriteAllBytes(Path.Combine(sandbox[plugin], plugin + ".dll"), [0x4D, 0x5A, 0x00, 0x01]);

    private static void CopyFolder(string from, string to)
    {
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from))
        {
            File.Copy(file, Path.Combine(to, Path.GetFileName(file)));
        }
    }
}
