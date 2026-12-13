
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
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        using var watcher = new PluginWatcher(host, sandbox.Root, s_delay);
        var reloads = new List<PluginReloadedEventArgs>();
        watcher.Reloaded += (_, e) =>
        {
            lock (reloads)
            {
                reloads.Add(e);
            }
        };

        watcher.OnError(new InternalBufferOverflowException());
        await Task.Delay(s_delay * 10);
        Assert.Empty(reloads);

        var dll = Path.Combine(sandbox["Shouter"], "Shouter.dll");
        File.SetLastWriteTimeUtc(dll, DateTime.UtcNow.AddMinutes(1));
        watcher.OnError(new InternalBufferOverflowException());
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
        using var sandbox = new PluginSandbox();
        using var source = new PluginSandbox("Greeter");
        using var host = TestHost.Create();
        using var watcher = new PluginWatcher(host, sandbox.Root, s_delay);
        var failed = NextEvent.Of<PluginReloadFailedEventArgs>(h => watcher.ReloadFailed += h);

        Directory.Delete(sandbox.Root);
        watcher.OnError(new IOException("watched folder removed"));
        Assert.Equal(sandbox.Root, (await failed.WaitAsync(s_eventTimeout)).Directory);

        var loaded = NextEvent.Of<PluginReloadedEventArgs>(h => watcher.Reloaded += h);
        Directory.CreateDirectory(sandbox.Root);
        Directory.Move(source["Greeter"], sandbox["Greeter"]);

        Assert.Equal(["Greeter"], (await loaded.WaitAsync(s_eventTimeout)).Loaded.Select(p => p.Key));
    }

    /// <summary>A subfolder moved into a plug-in folder in one step (such as native libraries) reloads the plug-in.</summary>
    [Fact]
    public async Task Moving_a_subfolder_in_reloads_the_plugin()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var staging = new PluginSandbox();
        using var host = TestHost.Create();
        host.Load(sandbox["Greeter"]);
        using var watcher = new PluginWatcher(host, sandbox.Root, s_delay);
        var reloaded = NextEvent.Of<PluginReloadedEventArgs>(h => watcher.Reloaded += h);

        var runtimes = Directory.CreateDirectory(Path.Combine(staging.Root, "runtimes")).FullName;
        await File.WriteAllBytesAsync(Path.Combine(runtimes, "native.so"), [1, 2, 3]);
        Directory.Move(runtimes, Path.Combine(sandbox["Greeter"], "runtimes"));
        var args = await reloaded.WaitAsync(s_eventTimeout);

        Assert.Equal(["Greeter"], args.Loaded.Select(p => p.Key));
        Assert.True(args.Unloaded!.WaitForCollection(TestHost.CollectionTimeout), "Old generation still in memory");
    }
}
