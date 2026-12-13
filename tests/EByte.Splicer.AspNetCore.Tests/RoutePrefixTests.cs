namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>Tests that plug-in routes are put below the plug-in's key.</summary>
[Collection(SerialTests.Name)]
public sealed class RoutePrefixTests
{
    /// <summary>Routes start with the default prefix and the key, in any casing; the bare route does not exist.</summary>
    [Fact]
    public async Task Routes_are_prefixed_with_the_plugin_key()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);

        Assert.Equal((200, "[]"), await webTestHost.GetAsync("/api/todoapi/todos"));
        Assert.Equal((200, "[]"), await webTestHost.GetAsync("/api/TodoApi/todos"));
        Assert.Equal(404, (await webTestHost.GetAsync("/todos")).Status);
        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>An absolute route (<c>/x</c>, <c>~/x</c>, <c>/~/x</c>) cannot escape the plug-in's prefix.</summary>
    [Fact]
    public async Task Absolute_routes_stay_below_the_prefix()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);

        foreach (var route in new[] { "health", "health-app", "health-root" })
        {
            Assert.Equal((200, "ok"), await webTestHost.GetAsync($"/api/todoapi/{route}"));
            Assert.Equal(404, (await webTestHost.GetAsync($"/{route}")).Status);
        }

        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>The prefix template is configurable.</summary>
    [Fact]
    public async Task Prefix_is_configurable()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync(o => o.RoutePrefix = "plugins/[plugin]/v1");
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);

        Assert.Equal((200, "[]"), await webTestHost.GetAsync("/plugins/todoapi/v1/todos"));
        Assert.Equal(404, (await webTestHost.GetAsync("/api/todoapi/todos")).Status);
        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>A prefix without the key would let plug-ins collide, so it is refused.</summary>
    [Fact]
    public void Prefix_without_placeholder_is_refused()
    {
        Assert.Throws<ArgumentException>(() => new PluginControllerOptions { RoutePrefix = "api" });
    }
}
