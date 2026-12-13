
namespace EByte.Splicer.Tests;

/// <summary>Reload and watcher tests for symbolic links, changed ids and unexpected errors.</summary>
[Collection(SerialTests.Name)]
public sealed class ReloadEdgeCaseTests
{
    private static readonly TimeSpan s_eventTimeout = TimeSpan.FromSeconds(15);

    /// <summary>A plug-in folder that is a link switched to a new release is reloaded from the new target.</summary>
    [Fact]
    public void Reload_follows_a_switched_folder_link()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var v2 = new PluginSandbox("Greeter");
        using var plugins = new PluginSandbox();
        var link = Path.Combine(plugins.Root, "Greeter");
        if (!TryLink(link, pluginSandbox["Greeter"]))
        {
            return; // symbolic links need extra rights on Windows
        }

        using var pluginHost = TestHost.Create();
        pluginHost.Load(link);
        File.WriteAllBytes(Path.Combine(v2["Greeter"], "Greeter.dll"), [0x4D, 0x5A, 0x00, 0x01]);
        Directory.Delete(link);
        Directory.CreateSymbolicLink(link, v2["Greeter"]);

        // The new target is read: its broken DLL is found, and the running version stays.
        Assert.Throws<PluginException>(() => pluginHost.Reload("Greeter"));
        Assert.Equal(link, Assert.Single(pluginHost.Plugins).Directory);
    }

    /// <summary>A watcher on a linked root folder reloads the plug-ins loaded through that link.</summary>
    [Fact]
    public async Task Watcher_works_through_a_linked_root()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var linksPluginSandbox = new PluginSandbox();
        var root = Path.Combine(linksPluginSandbox.Root, "plugins");
        if (!TryLink(root, pluginSandbox.Root))
        {
            return;
        }

        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(root);
        using var pluginWatcher = new PluginWatcher(pluginHost, root, TimeSpan.FromMilliseconds(200));
        var reloaded = Next<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);

        var dll = Path.Combine(root, "Greeter", "Greeter.dll");
        await File.WriteAllBytesAsync(dll, await File.ReadAllBytesAsync(dll));
        var pluginReloadedEventArgs = await reloaded.WaitAsync(s_eventTimeout);

        Assert.NotNull(pluginReloadedEventArgs.Unloaded);
        Assert.Equal(["Greeter"], pluginReloadedEventArgs.Loaded.Select(p => p.Key));
    }

    /// <summary>A reload whose folder now holds a different plug-in (another id) is refused before anything is unloaded.</summary>
    [Fact]
    public void Reload_of_a_folder_that_now_holds_another_plugin_is_refused()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var greeterPluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        foreach (var file in Directory.GetFiles(pluginSandbox["Shouter"]))
        {
            File.Delete(file);
        }

        foreach (var file in Directory.GetFiles(greeterPluginSandbox["Greeter"]))
        {
            File.Copy(file, Path.Combine(pluginSandbox["Shouter"], Path.GetFileName(file)));
        }

        var ex = Assert.Throws<PluginException>(() => pluginHost.Reload("Shouter"));

        Assert.Contains("different plug-in", ex.Message, StringComparison.Ordinal);
        Assert.Equal(["Greeter", "Shouter"], pluginHost.Plugins.Select(p => p.Key));
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
    }

    /// <summary>An unexpected exception during a watcher reload is reported instead of ending the process.</summary>
    [Fact]
    public async Task Watcher_reports_unexpected_errors()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var sourcePluginSandbox = new PluginSandbox("Greeter");
        var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Greeter"]);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, TimeSpan.FromMilliseconds(100));
        var failed = Next<PluginReloadFailedEventArgs>(h => pluginWatcher.ReloadFailed += h);
        pluginHost.Dispose();

        var copy = Path.Combine(pluginSandbox.Root, "Copy");
        Directory.CreateDirectory(copy);
        File.Copy(Path.Combine(sourcePluginSandbox["Greeter"], "Greeter.dll"), Path.Combine(copy, "Greeter.dll"));
        var pluginReloadFailedEventArgs = await failed.WaitAsync(s_eventTimeout);

        Assert.IsType<ObjectDisposedException>(pluginReloadFailedEventArgs.Error);
    }

    private static bool TryLink(string path, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(path, target);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static Task<T> Next<T>(Action<EventHandler<T>> subscribe)
    {
        var next = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        subscribe((_, e) => next.TrySetResult(e));
        return next.Task;
    }
}
