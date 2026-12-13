namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>Tests that loading and unloading plug-ins does not disturb requests that run at the same time.</summary>
[Collection(SerialTests.Name)]
public sealed class TrafficTests
{
    /// <summary>Requests to the host keep succeeding while a plug-in is loaded and unloaded repeatedly.</summary>
    [Fact]
    public async Task Load_and_unload_under_request_traffic()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        using var stopCancellationTokenSource = new CancellationTokenSource();
        var failures = new List<int>();

        async Task SendAsync()
        {
            while (!stopCancellationTokenSource.IsCancellationRequested)
            {
                var (status, _) = await webTestHost.GetAsync("/host");
                var (todos, _) = await webTestHost.GetAsync("/api/todoapi/todos");
                lock (failures)
                {
                    failures.AddRange(new[] { status, todos }.Where(s => s is not 200 and not 404));
                }
            }
        }

        var traffic = Enumerable.Range(0, 4).Select(_ => Task.Run(SendAsync)).ToList();
        for (var round = 0; round < 5; round++)
        {
            await Task.Run(() => webTestHost.Plugins.Load(pluginSandbox["TodoApi"]));
            await Task.Delay(50);
            await Task.Run(() => webTestHost.Plugins.Unload("TodoApi"));
        }

        await stopCancellationTokenSource.CancelAsync();
        await Task.WhenAll(traffic);
        Assert.Empty(failures);
    }
}
