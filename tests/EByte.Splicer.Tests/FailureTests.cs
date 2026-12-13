using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests;

/// <summary>Tests that failing plug-ins and failing handlers leave the host in a clean state.</summary>
[Collection(SerialTests.Name)]
public sealed class FailureTests : IDisposable
{
    /// <summary>Initializes a new instance with all faults off.</summary>
    public FailureTests()
    {
        FaultSwitches.Reset();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        FaultSwitches.Reset();
    }

    /// <summary>An entry class that implements IPlugin through a generic base class is found.</summary>
    [Fact]
    public void Entry_class_with_a_base_class_is_found()
    {
        using var pluginSandbox = new PluginSandbox("Faulty");
        using var pluginHost = TestHost.Create();

        Assert.Equal("Faulty", pluginHost.Load(pluginSandbox["Faulty"]).Key);
        Assert.False(pluginHost.Plugins[0].IsContractPackage);
    }

    /// <summary>Stop errors are detached copies: holding the result does not keep the plug-in alive.</summary>
    [Fact]
    public void Stop_errors_do_not_keep_the_plugin_in_memory()
    {
        using var pluginSandbox = new PluginSandbox("Faulty");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Faulty"]);
        FaultSwitches.ThrowOnStopping = true;

        var unloadResult = pluginHost.Unload("Faulty");

        var pluginError = Assert.Single(unloadResult.StopErrors);
        Assert.Equal("Faulty", pluginError.PluginKey);
        Assert.Equal(typeof(InvalidOperationException).FullName, pluginError.ExceptionType);
        Assert.Equal("Faulty failed to stop.", pluginError.Message);
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>Services that only implement IAsyncDisposable are disposed without errors.</summary>
    [Fact]
    public void Async_only_services_are_disposed()
    {
        using var pluginSandbox = new PluginSandbox("Faulty");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Faulty"]);
        var before = HostEvents.DisposedServices;

        var unloadResult = pluginHost.Unload("Faulty");

        Assert.Empty(unloadResult.StopErrors);
        Assert.Equal(before + 1, HostEvents.DisposedServices);
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A plug-in whose OnStarted throws is stopped, rolled back and collected.</summary>
    [Fact]
    public void Failed_start_is_rolled_back_and_collected()
    {
        using var pluginSandbox = new PluginSandbox("Faulty");
        using var pluginHost = TestHost.Create();
        FaultSwitches.ThrowOnStarted = true;

        var ex = Assert.Throws<PluginException>(() => pluginHost.Load(pluginSandbox["Faulty"]));

        Assert.Contains("Faulty failed to start.", ex.Message, StringComparison.Ordinal);
        Assert.Null(ex.InnerException);
        Assert.False(pluginHost.IsLoaded("Faulty"));
        Assert.Equal(1, FaultSwitches.Stopped);
        Assert.True(TestHost.CollectUntil(() => !TestHost.IsAssemblyLoaded("Faulty")), "The failed plug-in is still in memory.");
    }

    /// <summary>Other threads do not get services from a plug-in that is still starting; the starting thread does.</summary>
    [Fact]
    public void Starting_plugin_is_hidden_from_other_threads()
    {
        using var pluginSandbox = new PluginSandbox("Faulty");
        using var pluginHost = TestHost.Create();
        int? onStartingThread = null;
        int? onOtherThread = null;
        FaultSwitches.Starting = () =>
        {
            onStartingThread = pluginHost.GetServices<ICommand>().Count;
            var otherThread = new Thread(() => onOtherThread = pluginHost.GetServices<ICommand>().Count);
            otherThread.Start(); // a real thread: Task.Run(...).Result may run the task inline on this one
            otherThread.Join();
        };
        FaultSwitches.ThrowOnStarted = true;

        Assert.Throws<PluginException>(() => pluginHost.Load(pluginSandbox["Faulty"]));

        Assert.Equal(1, onStartingThread);
        Assert.Equal(0, onOtherThread);
        Assert.True(TestHost.CollectUntil(() => !TestHost.IsAssemblyLoaded("Faulty")), "The failed plug-in is still in memory.");
    }

    /// <summary>A plug-in that fails to start does not keep unrelated plug-ins from loading.</summary>
    [Fact]
    public void Failed_start_skips_only_the_failed_plugin()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter", "Faulty");
        using var pluginHost = TestHost.Create();
        FaultSwitches.ThrowOnStarted = true;

        var ex = Assert.Throws<PluginException>(() => pluginHost.LoadAll(pluginSandbox.Root));

        Assert.Equal(["Greeter", "Shouter"], ex.Loaded.Select(p => p.Key).Order());
        Assert.Equal(["Greeter", "Shouter"], pluginHost.Plugins.Select(p => p.Key).Order());
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
    }

    /// <summary>A folder with a broken DLL does not keep the other plug-ins from loading.</summary>
    [Fact]
    public void Broken_folder_skips_only_that_folder()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        var broken = Directory.CreateDirectory(pluginSandbox["Broken"]).FullName;
        File.WriteAllBytes(Path.Combine(broken, "Broken.dll"), [1, 2, 3]);
        using var pluginHost = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => pluginHost.LoadAll(pluginSandbox.Root));

        Assert.Contains("Broken", ex.Message, StringComparison.Ordinal);
        Assert.Equal(["Greeter"], ex.Loaded.Select(p => p.Key));
        Assert.Equal(["Greeter"], pluginHost.Plugins.Select(p => p.Key));
    }

    /// <summary>When the new generation fails to start, the caller still gets the old one's unload result.</summary>
    [Fact]
    public void Failed_reload_returns_the_old_generation()
    {
        using var pluginSandbox = new PluginSandbox("Faulty");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Faulty"]);
        FaultSwitches.ThrowOnStarted = true;

        var ex = Assert.Throws<PluginException>(() => pluginHost.Reload("Faulty"));

        Assert.NotNull(ex.Unloaded);
        Assert.Equal(["Faulty"], ex.Unloaded.UnloadedPlugins);
        Assert.False(pluginHost.IsLoaded("Faulty"));
        Assert.True(ex.Unloaded.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>When a watched reload fails to start, the dependents are loaded again once the plug-in starts.</summary>
    [Fact]
    public void Failed_watched_reload_loads_the_dependents_again()
    {
        using var pluginSandbox = FaultyWithDependent();
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, TimeSpan.FromMilliseconds(500));
        FaultSwitches.ThrowOnStarted = true;

        Touch(pluginSandbox, 1);
        Assert.True(SpinWait.SpinUntil(() => FaultSwitches.Stopped == 2, TimeSpan.FromSeconds(15)), "The reload did not fail.");
        FaultSwitches.ThrowOnStarted = false;

        Assert.False(pluginHost.IsLoaded("LoudGreeter"));
        Assert.True(SpinWait.SpinUntil(() => pluginHost.IsLoaded("Faulty") && pluginHost.IsLoaded("LoudGreeter"), TimeSpan.FromSeconds(15)), "LoudGreeter was not loaded again.");
    }

    /// <summary>When a failed watched reload is fixed only after the watcher gave up, the dependents are loaded again too.</summary>
    [Fact]
    public void Failed_watched_reload_fixed_later_loads_the_dependents_again()
    {
        using var pluginSandbox = FaultyWithDependent();
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        using var pluginWatcher = new PluginWatcher(pluginHost, pluginSandbox.Root, TimeSpan.FromMilliseconds(100));
        using var gaveUpManualResetEventSlim = new ManualResetEventSlim();
        pluginWatcher.ReloadFailed += (_, e) =>
        {
            if (Path.GetFileName(e.Directory) == "Faulty")
            {
                gaveUpManualResetEventSlim.Set();
            }
        };
        FaultSwitches.ThrowOnStarted = true;

        Touch(pluginSandbox, 1);
        Assert.True(gaveUpManualResetEventSlim.Wait(TimeSpan.FromSeconds(15)), "The watcher did not give up on Faulty.");
        Thread.Sleep(TimeSpan.FromSeconds(1)); // let any retries still pending run out, as with a fix deployed much later
        FaultSwitches.ThrowOnStarted = false;
        Touch(pluginSandbox, 2); // the fixed version is deployed

        Assert.True(SpinWait.SpinUntil(() => pluginHost.IsLoaded("Faulty") && pluginHost.IsLoaded("LoudGreeter"), TimeSpan.FromSeconds(15)), "LoudGreeter was not loaded again.");
    }

    /// <summary>A host event handler that throws neither stops an unload halfway nor keeps a plug-in alive.</summary>
    [Fact]
    public void Throwing_unload_handler_does_not_stop_the_unload()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        pluginHost.PluginUnloading += (_, _) => throw new InvalidOperationException("handler failed");

        var unloadResult = pluginHost.Unload("Greeter");

        Assert.Empty(pluginHost.Plugins);
        Assert.Equal(["Shouter", "Greeter"], unloadResult.StopErrors.Select(e => e.PluginKey));
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A PluginLoaded handler that throws does not abort the rest of the load plan.</summary>
    [Fact]
    public void Throwing_load_handler_does_not_stop_loading()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var pluginHost = TestHost.Create();
        pluginHost.PluginLoaded += (_, _) => throw new InvalidOperationException("handler failed");

        pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal("HELLO, WORLD!", TestHost.Shout(pluginHost, "World"));
    }

    /// <summary>A folder with an id that is already loaded from another folder is rejected, not skipped.</summary>
    [Fact]
    public void Same_id_from_another_folder_is_rejected()
    {
        using var firstPluginSandbox = new PluginSandbox("Greeter");
        using var secondPluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(firstPluginSandbox["Greeter"]);

        var ex = Assert.Throws<PluginException>(() => pluginHost.LoadAll(secondPluginSandbox.Root));

        Assert.Contains("already loaded from", ex.Message, StringComparison.Ordinal);
        Assert.Equal(firstPluginSandbox["Greeter"], pluginHost.Plugins.Single().Directory);
        Assert.Empty(pluginHost.LoadAll(firstPluginSandbox.Root)); // the same folder again is not an error
    }

    /// <summary>A disposed host has unloaded its plug-ins and refuses to load more.</summary>
    [Fact]
    public void Disposed_host_refuses_to_load()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Greeter"]);

        pluginHost.Dispose();

        Assert.Empty(pluginHost.Plugins);
        Assert.Throws<ObjectDisposedException>(() => pluginHost.Load(pluginSandbox["Greeter"]));
    }

    /// <summary>Makes a sandbox where Faulty ships the Greeter contract, so LoudGreeter depends on it.</summary>
    private static PluginSandbox FaultyWithDependent()
    {
        var pluginSandbox = new PluginSandbox("Faulty", "LoudGreeter", "Greeter");
        File.Move(Path.Combine(pluginSandbox["Greeter"], "Greeter.Contracts.dll"), Path.Combine(pluginSandbox["Faulty"], "Greeter.Contracts.dll"));
        Directory.Delete(pluginSandbox["Greeter"], recursive: true);
        File.Delete(Path.Combine(pluginSandbox["Faulty"], "Faulty.deps.json")); // without it the whole folder is probed
        return pluginSandbox;
    }

    /// <summary>Changes Faulty.dll's write time, as a new deployment would.</summary>
    private static void Touch(PluginSandbox pluginSandbox, int minutesAhead)
    {
        File.SetLastWriteTimeUtc(Path.Combine(pluginSandbox["Faulty"], "Faulty.dll"), DateTime.UtcNow.AddMinutes(minutesAhead));
    }
}
