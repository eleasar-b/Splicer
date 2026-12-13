using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>Tests that unloading waits for the requests that are still running in a plug-in.</summary>
[Collection(SerialTests.Name)]
public sealed class DrainTests
{
    /// <summary>Sends a slow request and waits until it has reached the controller, so it is surely in flight.</summary>
    private static async Task<Task<(int Status, string Body)>> StartSlowRequestAsync(WebTestHost webTestHost, int milliseconds, string action = "slow")
    {
        while (SlowRequests.Started.Wait(0) || SlowRequests.Finished.Wait(0))
        {
            // Forget the requests that have already finished.
        }

        var request = webTestHost.GetAsync($"/api/slowapi/{action}/{milliseconds}");
        Assert.True(await SlowRequests.Started.WaitAsync(TimeSpan.FromSeconds(10)), "The request never reached the controller.");
        return request;
    }

    /// <summary>Unloading waits until a running request has finished, and the request succeeds.</summary>
    [Fact]
    public async Task Unload_waits_for_in_flight_requests()
    {
        using var pluginSandbox = new PluginSandbox("SlowApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["SlowApi"]);
        Assert.Equal(200, (await webTestHost.GetAsync("/api/slowapi/slow/0")).Status);

        var request = await StartSlowRequestAsync(webTestHost, 1000);
        var unloadResult = await Task.Run(() => webTestHost.Plugins.Unload("SlowApi"));

        Assert.True(SlowRequests.Finished.Wait(0), "Unload returned before the request had finished.");
        Assert.Equal((200, "Waited 1000 ms"), await request);
        Assert.Equal(404, (await webTestHost.GetAsync("/api/slowapi/slow/0")).Status);
        await LeakAssert.CollectedAsync(unloadResult);
    }

    /// <summary>After the drain timeout the plug-in is unloaded anyway; it is collected once the request ends.</summary>
    [Fact]
    public async Task Unload_gives_up_waiting_after_the_drain_timeout()
    {
        using var pluginSandbox = new PluginSandbox("SlowApi");
        await using var webTestHost = await WebTestHost.StartAsync(o => o.DrainTimeout = TimeSpan.FromMilliseconds(100));
        webTestHost.Plugins.Load(pluginSandbox["SlowApi"]);
        Assert.Equal(200, (await webTestHost.GetAsync("/api/slowapi/slow/0")).Status);

        var request = await StartSlowRequestAsync(webTestHost, 5000);
        var unloadResult = await Task.Run(() => webTestHost.Plugins.Unload("SlowApi"));

        Assert.False(SlowRequests.Finished.Wait(0), "Unload waited for the request.");
        Assert.Equal((200, "Waited 5000 ms"), await request);
        await LeakAssert.CollectedAsync(unloadResult);
    }

    /// <summary>A request that calls IExtensions&lt;T&gt;.GetAll() while its plug-in is unloaded is not blocked by the unload.</summary>
    [Fact]
    public async Task Request_using_extensions_finishes_during_the_unload()
    {
        using var pluginSandbox = new PluginSandbox("SlowApi");
        await using var webTestHost = await WebTestHost.StartAsync(o => o.DrainTimeout = TimeSpan.FromSeconds(30));
        webTestHost.Plugins.Load(pluginSandbox["SlowApi"]);
        Assert.Equal(200, (await webTestHost.GetAsync("/api/slowapi/slow/0")).Status);

        var request = await StartSlowRequestAsync(webTestHost, 500, "slow/extensions");
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();
        var unloadResult = await Task.Run(() => webTestHost.Plugins.Unload("SlowApi"));

        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"The unload took {stopwatch.Elapsed}: the request was blocked.");
        Assert.Equal((200, "Found 0 commands"), await request);
        await LeakAssert.CollectedAsync(unloadResult);
    }
}
