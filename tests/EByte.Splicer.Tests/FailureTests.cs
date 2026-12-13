using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests;

/// <summary>Tests that failing plug-ins and failing handlers leave the host in a clean state.</summary>
[Collection(SerialTests.Name)]
public sealed class FailureTests : IDisposable
{
    /// <summary>Initializes a new instance with all faults off.</summary>
    public FailureTests() => FaultSwitches.Reset();

    /// <inheritdoc />
    public void Dispose() => FaultSwitches.Reset();

    /// <summary>An entry class that implements IPlugin through a generic base class is found.</summary>
    [Fact]
    public void Entry_class_with_a_base_class_is_found()
    {
        using var sandbox = new PluginSandbox("Faulty");
        using var host = TestHost.Create();

        Assert.Equal("Faulty", host.Load(sandbox["Faulty"]).Key);
        Assert.False(host.Plugins[0].IsContractPackage);
    }

    /// <summary>Stop errors are detached copies: holding the result does not keep the plug-in alive.</summary>
    [Fact]
    public void Stop_errors_do_not_keep_the_plugin_in_memory()
    {
        using var sandbox = new PluginSandbox("Faulty");
        using var host = TestHost.Create();
        host.Load(sandbox["Faulty"]);
        FaultSwitches.ThrowOnStopping = true;

        var result = host.Unload("Faulty");

        var error = Assert.Single(result.StopErrors);
        Assert.Equal("Faulty", error.PluginKey);
        Assert.Equal(typeof(InvalidOperationException).FullName, error.ExceptionType);
        Assert.Equal("Faulty failed to stop.", error.Message);
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>Services that only implement IAsyncDisposable are disposed without errors.</summary>
    [Fact]
    public void Async_only_services_are_disposed()
    {
        using var sandbox = new PluginSandbox("Faulty");
        using var host = TestHost.Create();
        host.Load(sandbox["Faulty"]);
        var before = HostEvents.DisposedServices;

        var result = host.Unload("Faulty");

        Assert.Empty(result.StopErrors);
        Assert.Equal(before + 1, HostEvents.DisposedServices);
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A plug-in whose OnStarted throws is stopped, rolled back and collected.</summary>
    [Fact]
    public void Failed_start_is_rolled_back_and_collected()
    {
        using var sandbox = new PluginSandbox("Faulty");
        using var host = TestHost.Create();
        FaultSwitches.ThrowOnStarted = true;

        var ex = Assert.Throws<PluginException>(() => host.Load(sandbox["Faulty"]));

        Assert.Contains("Faulty failed to start.", ex.Message, StringComparison.Ordinal);
        Assert.Null(ex.InnerException);
        Assert.False(host.IsLoaded("Faulty"));
        Assert.Equal(1, FaultSwitches.Stopped);
        Assert.True(TestHost.CollectUntil(() => !TestHost.IsAssemblyLoaded("Faulty")), "The failed plug-in is still in memory.");
    }

    /// <summary>Other threads do not get services from a plug-in that is still starting; the starting thread does.</summary>
    [Fact]
    public void Starting_plugin_is_hidden_from_other_threads()
    {
        using var sandbox = new PluginSandbox("Faulty");
        using var host = TestHost.Create();
        int? onStartingThread = null;
        int? onOtherThread = null;
        FaultSwitches.Starting = () =>
        {
            onStartingThread = host.GetServices<ICommand>().Count;
            var other = new Thread(() => onOtherThread = host.GetServices<ICommand>().Count);
            other.Start(); // a real thread: Task.Run(...).Result may run the task inline on this one
            other.Join();
        };
        FaultSwitches.ThrowOnStarted = true;

        Assert.Throws<PluginException>(() => host.Load(sandbox["Faulty"]));

        Assert.Equal(1, onStartingThread);
        Assert.Equal(0, onOtherThread);
        Assert.True(TestHost.CollectUntil(() => !TestHost.IsAssemblyLoaded("Faulty")), "The failed plug-in is still in memory.");
    }

    /// <summary>A plug-in that fails to start does not keep unrelated plug-ins from loading.</summary>
    [Fact]
    public void Failed_start_skips_only_the_failed_plugin()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter", "Faulty");
        using var host = TestHost.Create();
        FaultSwitches.ThrowOnStarted = true;

        var ex = Assert.Throws<PluginException>(() => host.LoadAll(sandbox.Root));

        Assert.Equal(["Greeter", "Shouter"], ex.Loaded.Select(p => p.Key).Order());
        Assert.Equal(["Greeter", "Shouter"], host.Plugins.Select(p => p.Key).Order());
        Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));
    }

    /// <summary>A folder with a broken DLL does not keep the other plug-ins from loading.</summary>
    [Fact]
    public void Broken_folder_skips_only_that_folder()
    {
        using var sandbox = new PluginSandbox("Greeter");
        var broken = Directory.CreateDirectory(sandbox["Broken"]).FullName;
        File.WriteAllBytes(Path.Combine(broken, "Broken.dll"), [1, 2, 3]);
        using var host = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => host.LoadAll(sandbox.Root));

        Assert.Contains("Broken", ex.Message, StringComparison.Ordinal);
        Assert.Equal(["Greeter"], ex.Loaded.Select(p => p.Key));
        Assert.Equal(["Greeter"], host.Plugins.Select(p => p.Key));
    }

    /// <summary>When the new generation fails to start, the caller still gets the old one's unload result.</summary>
    [Fact]
    public void Failed_reload_returns_the_old_generation()
    {
        using var sandbox = new PluginSandbox("Faulty");
        using var host = TestHost.Create();
        host.Load(sandbox["Faulty"]);
        FaultSwitches.ThrowOnStarted = true;

        var ex = Assert.Throws<PluginException>(() => host.Reload("Faulty"));

        Assert.NotNull(ex.Unloaded);
        Assert.Equal(["Faulty"], ex.Unloaded.UnloadedPlugins);
        Assert.False(host.IsLoaded("Faulty"));
        Assert.True(ex.Unloaded.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>When a watched reload fails to start, the dependents are loaded again once the plug-in starts.</summary>
    [Fact]
    public void Failed_watched_reload_loads_the_dependents_again()
    {
        using var sandbox = FaultyWithDependent();
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        using var watcher = new PluginWatcher(host, sandbox.Root, TimeSpan.FromMilliseconds(500));
        FaultSwitches.ThrowOnStarted = true;

        Touch(sandbox, 1);
        Assert.True(SpinWait.SpinUntil(() => FaultSwitches.Stopped == 2, TimeSpan.FromSeconds(15)), "The reload did not fail.");
        FaultSwitches.ThrowOnStarted = false;

        Assert.False(host.IsLoaded("LoudGreeter"));
        Assert.True(SpinWait.SpinUntil(() => host.IsLoaded("Faulty") && host.IsLoaded("LoudGreeter"), TimeSpan.FromSeconds(15)), "LoudGreeter was not loaded again.");
    }

    /// <summary>When a failed watched reload is fixed only after the watcher gave up, the dependents are loaded again too.</summary>
    [Fact]
    public void Failed_watched_reload_fixed_later_loads_the_dependents_again()
    {
        using var sandbox = FaultyWithDependent();
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        using var watcher = new PluginWatcher(host, sandbox.Root, TimeSpan.FromMilliseconds(100));
        using var gaveUp = new ManualResetEventSlim();
        watcher.ReloadFailed += (_, e) =>
        {
            if (Path.GetFileName(e.Directory) == "Faulty")
            {
                gaveUp.Set();
            }
        };
        FaultSwitches.ThrowOnStarted = true;

        Touch(sandbox, 1);
        Assert.True(gaveUp.Wait(TimeSpan.FromSeconds(15)), "The watcher did not give up on Faulty.");
        Thread.Sleep(TimeSpan.FromSeconds(1)); // let any retries still pending run out, as with a fix deployed much later
        FaultSwitches.ThrowOnStarted = false;
        Touch(sandbox, 2); // the fixed version is deployed

        Assert.True(SpinWait.SpinUntil(() => host.IsLoaded("Faulty") && host.IsLoaded("LoudGreeter"), TimeSpan.FromSeconds(15)), "LoudGreeter was not loaded again.");
    }

    /// <summary>A host event handler that throws neither stops an unload halfway nor keeps a plug-in alive.</summary>
    [Fact]
    public void Throwing_unload_handler_does_not_stop_the_unload()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        host.PluginUnloading += (_, _) => throw new InvalidOperationException("handler failed");

        var result = host.Unload("Greeter");

        Assert.Empty(host.Plugins);
        Assert.Equal(["Shouter", "Greeter"], result.StopErrors.Select(e => e.PluginKey));
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>A PluginLoaded handler that throws does not abort the rest of the load plan.</summary>
    [Fact]
    public void Throwing_load_handler_does_not_stop_loading()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        using var host = TestHost.Create();
        host.PluginLoaded += (_, _) => throw new InvalidOperationException("handler failed");

        host.LoadAll(sandbox.Root);

        Assert.Equal("HELLO, WORLD!", TestHost.Shout(host, "World"));
    }

    /// <summary>A folder with an id that is already loaded from another folder is rejected, not skipped.</summary>
    [Fact]
    public void Same_id_from_another_folder_is_rejected()
    {
        using var first = new PluginSandbox("Greeter");
        using var second = new PluginSandbox("Greeter");
        using var host = TestHost.Create();
        host.Load(first["Greeter"]);

        var ex = Assert.Throws<PluginException>(() => host.LoadAll(second.Root));

        Assert.Contains("already loaded from", ex.Message, StringComparison.Ordinal);
        Assert.Equal(first["Greeter"], host.Plugins.Single().Directory);
        Assert.Empty(host.LoadAll(first.Root)); // the same folder again is not an error
    }

    /// <summary>A disposed host has unloaded its plug-ins and refuses to load more.</summary>
    [Fact]
    public void Disposed_host_refuses_to_load()
    {
        using var sandbox = new PluginSandbox("Greeter");
        var host = TestHost.Create();
        host.Load(sandbox["Greeter"]);

        host.Dispose();

        Assert.Empty(host.Plugins);
        Assert.Throws<ObjectDisposedException>(() => host.Load(sandbox["Greeter"]));
    }

    /// <summary>Makes a sandbox where Faulty ships the Greeter contract, so LoudGreeter depends on it.</summary>
    private static PluginSandbox FaultyWithDependent()
    {
        var sandbox = new PluginSandbox("Faulty", "LoudGreeter", "Greeter");
        File.Move(Path.Combine(sandbox["Greeter"], "Greeter.Contracts.dll"), Path.Combine(sandbox["Faulty"], "Greeter.Contracts.dll"));
        Directory.Delete(sandbox["Greeter"], recursive: true);
        File.Delete(Path.Combine(sandbox["Faulty"], "Faulty.deps.json")); // without it the whole folder is probed
        return sandbox;
    }

    /// <summary>Changes Faulty.dll's write time, as a new deployment would.</summary>
    private static void Touch(PluginSandbox sandbox, int minutesAhead)
        => File.SetLastWriteTimeUtc(Path.Combine(sandbox["Faulty"], "Faulty.dll"), DateTime.UtcNow.AddMinutes(minutesAhead));
}
