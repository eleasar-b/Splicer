using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;

namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>Tests that plug-ins add controllers to an ASP.NET Core application and take them away again.</summary>
[Collection(SerialTests.Name)]
public sealed class ControllerTests
{
    /// <summary>The main scenario: load, call, unload, 404, and the plug-in is gone from memory.</summary>
    [Fact]
    public async Task Plugin_controllers_work_until_unload_and_the_plugin_is_collected()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        Assert.Equal(404, (await webTestHost.GetAsync("/api/todoapi/todos")).Status);

        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);
        Assert.Equal((200, "[]"), await webTestHost.GetAsync("/api/todoapi/todos"));
        using (var createdHttpResponseMessage = await webTestHost.Client.PostAsJsonAsync(new Uri("/api/todoapi/todos", UriKind.Relative), new { title = "Write tests" }))
        {
            Assert.Equal(201, (int)createdHttpResponseMessage.StatusCode);
            Assert.Equal("/api/todoapi/todos/1", createdHttpResponseMessage.Headers.Location?.AbsolutePath);
        }

        Assert.Equal((200, """{"id":1,"title":"Write tests","done":false}"""), await webTestHost.GetAsync("/api/todoapi/todos/1"));
        Assert.Equal(404, (await webTestHost.GetAsync("/api/todoapi/todos/2")).Status);

        var unloadResult = webTestHost.Plugins.Unload("TodoApi");

        Assert.Equal(404, (await webTestHost.GetAsync("/api/todoapi/todos")).Status);
        Assert.Equal((200, "host"), await webTestHost.GetAsync("/host"));
        await LeakAssert.CollectedAsync(unloadResult);
    }

    /// <summary>Collection must not depend on another request rebuilding the routing tables.</summary>
    [Fact]
    public async Task Plugin_is_collected_without_further_requests()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);
        Assert.Equal(200, (await webTestHost.GetAsync("/api/todoapi/todos")).Status);

        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>Handlers get plug-in services from a new scope per request and host services as well.</summary>
    [Fact]
    public async Task Each_request_gets_its_own_scope_of_the_plugin_container()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);

        var firstAbout = JsonSerializer.Deserialize<About>((await webTestHost.GetAsync("/api/todoapi/todos/about")).Body, JsonSerializerOptions.Web);
        var secondAbout = JsonSerializer.Deserialize<About>((await webTestHost.GetAsync("/api/todoapi/todos/about")).Body, JsonSerializerOptions.Web);

        Assert.Equal("TodoApi", firstAbout!.Plugin);
        Assert.NotEqual(firstAbout.Request, secondAbout!.Request);
        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>Plug-ins loaded before the endpoints are mapped are picked up.</summary>
    [Fact]
    public async Task Plugins_loaded_before_mapping_get_their_controllers()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync(beforeMap: host => host.Load(pluginSandbox["TodoApi"]));

        Assert.Equal((200, "[]"), await webTestHost.GetAsync("/api/todoapi/todos"));
        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>After a reload the plug-in's controllers come back with fresh state.</summary>
    [Fact]
    public async Task Reloaded_plugin_serves_its_controllers_again()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);
        using (await webTestHost.Client.PostAsJsonAsync(new Uri("/api/todoapi/todos", UriKind.Relative), new { title = "Before reload" }))
        {
        }

        var reloadResult = webTestHost.Plugins.Reload("TodoApi");

        Assert.Equal((200, "[]"), await webTestHost.GetAsync("/api/todoapi/todos"));
        await LeakAssert.CollectedAsync(reloadResult.Unloaded);
        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>Conventions from MapPluginControllers apply to every plug-in controller, which carries its plug-in key.</summary>
    [Fact]
    public async Task Host_conventions_apply_to_plugin_controllers()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync(configureEndpoints: conventions => conventions.AddEndpointFilter(PluginHeaderFilter.InvokeAsync));
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);

        using (var httpResponseMessage = await webTestHost.Client.GetAsync(new Uri("/api/todoapi/todos", UriKind.Relative)))
        {
            Assert.Equal("TodoApi", Assert.Single(httpResponseMessage.Headers.GetValues(PluginHeaderFilter.HeaderName)));
        }

        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>AddPluginControllers needs AddSplicer.</summary>
    [Fact]
    public void AddPluginControllers_requires_AddSplicer()
    {
        var serviceCollection = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => serviceCollection.AddPluginControllers());
    }
}
