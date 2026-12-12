using System.Diagnostics;

namespace Splicer.AspNetCore.Tests;

/// <summary>Tests that unloading waits for the requests that are still running in a plug-in.</summary>
[Collection(SerialTests.Name)]
public sealed class DrainTests
{
    /// <summary>Unloading waits until a running request has finished, and the request succeeds.</summary>
    [Fact]
    public async Task Unload_waits_for_in_flight_requests()
    {
        using var sandbox = new PluginSandbox("SlowApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["SlowApi"]);
        Assert.Equal(200, (await web.GetAsync("/slow/0")).Status);

        var request = web.GetAsync("/slow/1000");
        await Task.Delay(300);
        var clock = Stopwatch.StartNew();
        var result = await Task.Run(() => web.Plugins.Unload("SlowApi"));
        clock.Stop();

        Assert.True(request.IsCompleted, "Unload returned before the request had finished.");
        Assert.Equal((200, "Waited 1000 ms"), await request);
        Assert.InRange(clock.Elapsed, TimeSpan.FromMilliseconds(400), TimeSpan.FromSeconds(9));
        Assert.Equal(404, (await web.GetAsync("/slow/0")).Status);
        await LeakAssert.CollectedAsync(result);
    }

    /// <summary>After the drain timeout the plug-in is unloaded anyway; it is collected once the request ends.</summary>
    [Fact]
    public async Task Unload_gives_up_waiting_after_the_drain_timeout()
    {
        using var sandbox = new PluginSandbox("SlowApi");
        await using var web = await WebTestHost.StartAsync(o => o.DrainTimeout = TimeSpan.FromMilliseconds(100));
        web.Plugins.Load(sandbox["SlowApi"]);
        Assert.Equal(200, (await web.GetAsync("/slow/0")).Status);

        var request = web.GetAsync("/slow/2000");
        await Task.Delay(300);
        var clock = Stopwatch.StartNew();
        var result = await Task.Run(() => web.Plugins.Unload("SlowApi"));
        clock.Stop();

        Assert.False(request.IsCompleted);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1), $"Unload took {clock.Elapsed}.");
        Assert.Equal((200, "Waited 2000 ms"), await request);
        await LeakAssert.CollectedAsync(result);
    }
}
