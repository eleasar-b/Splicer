namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>Tests that a failing cache cleanup step does not stop an unload.</summary>
[Collection(SerialTests.Name)]
public sealed class CleanupFailureTests
{
    /// <summary>A hot reload handler that throws is logged; the plug-in is still unloaded and collected.</summary>
    [Fact]
    public async Task Throwing_hot_reload_handler_does_not_stop_the_unload()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);
        Assert.Equal(200, (await webTestHost.GetAsync("/api/todoapi/todos")).Status);
        var calls = ThrowingUpdateHandler.Calls;

        ThrowingUpdateHandler.Throw = true;
        UnloadResult unloadResult;
        try
        {
            unloadResult = webTestHost.Plugins.Unload("TodoApi");
        }
        finally
        {
            ThrowingUpdateHandler.Throw = false;
        }

        Assert.True(ThrowingUpdateHandler.Calls > calls, "The handler was not called.");
        Assert.Empty(unloadResult.StopErrors);
        Assert.False(webTestHost.Plugins.IsLoaded("TodoApi"));
        Assert.Equal(404, (await webTestHost.GetAsync("/api/todoapi/todos")).Status);
        await LeakAssert.CollectedAsync(unloadResult);
    }
}
