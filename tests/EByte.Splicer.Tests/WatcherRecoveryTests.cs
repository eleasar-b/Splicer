
namespace EByte.Splicer.Tests;

/// <summary>Tests for how <see cref="PluginWatcher"/> recovers from lost events and moved subfolders.</summary>
[Collection(SerialTests.Name)]
public sealed class WatcherRecoveryTests
{
    private static readonly TimeSpan s_eventTimeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan s_delay = TimeSpan.FromMilliseconds(100);

    /// <summary>After lost events (buffer overflow) only folders whose files changed are reloaded, once.</summary>
    [Fact]
    public async Task Rescan_after_an_overflow_reloads_only_changed_folders()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, s_delay);
        var reloads = new List<PluginReloadedEventArgs>();
        pluginWatcher.Reloaded += (_, e) =>
        {
            lock (reloads)
            {
                reloads.Add(e);
            }
        };

        pluginWatcher.OnError(new InternalBufferOverflowException());
        await Task.Delay(s_delay * 10);
        Assert.Empty(reloads);

        var dll = Path.Combine(pluginSandbox["Shouter"], "Shouter.dll");
        File.SetLastWriteTimeUtc(dll, DateTime.UtcNow.AddMinutes(1));
        pluginWatcher.OnError(new InternalBufferOverflowException());
        await Task.Delay(s_delay * 10);

        lock (reloads)
        {
            Assert.Equal(["Shouter"], reloads.Single().Loaded.Select(p => p.Key));
        }
    }

    /// <summary>
    /// A watcher whose root is gone for a while reports it and restarts with a growing delay, then
    /// picks up new folders again.
    /// </summary>
    [Fact]
    public async Task Watcher_restarts_after_its_root_was_gone()
    {
        using var pluginSandbox = new PluginSandbox();
        using var sourcePluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = TestHost.Create();
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, s_delay);
        var failed = NextEvent.Of<PluginReloadFailedEventArgs>(h => pluginWatcher.ReloadFailed += h);

        Directory.Delete(pluginSandbox.Root);
        pluginWatcher.OnError(new IOException("watched folder removed"));
        Assert.Equal(pluginSandbox.Root, (await failed.WaitAsync(s_eventTimeout)).Directory);

        var loaded = NextEvent.Of<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);
        Directory.CreateDirectory(pluginSandbox.Root);
        Directory.Move(sourcePluginSandbox["Greeter"], pluginSandbox["Greeter"]);

        Assert.Equal(["Greeter"], (await loaded.WaitAsync(s_eventTimeout)).Loaded.Select(p => p.Key));
    }

    /// <summary>A subfolder moved into a plug-in folder in one step (such as native libraries) reloads the plug-in.</summary>
    [Fact]
    public async Task Moving_a_subfolder_in_reloads_the_plugin()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var stagingPluginSandbox = new PluginSandbox();
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Greeter"]);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, s_delay);
        var reloaded = NextEvent.Of<PluginReloadedEventArgs>(h => pluginWatcher.Reloaded += h);

        var runtimes = Directory.CreateDirectory(Path.Combine(stagingPluginSandbox.Root, "runtimes")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(runtimes, "native.so"), [1, 2, 3]);
        Directory.Move(runtimes, Path.Combine(pluginSandbox["Greeter"], "runtimes"));
        var pluginReloadedEventArgs = await reloaded.WaitAsync(s_eventTimeout);

        Assert.Equal(["Greeter"], pluginReloadedEventArgs.Loaded.Select(p => p.Key));
        Assert.True(pluginReloadedEventArgs.Unloaded!.WaitForCollection(TestHost.CollectionTimeout), "Old generation still in memory");
    }
}
