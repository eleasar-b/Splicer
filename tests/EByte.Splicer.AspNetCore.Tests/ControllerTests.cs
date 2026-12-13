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
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        Assert.Equal(404, (await web.GetAsync("/api/todoapi/todos")).Status);

        web.Plugins.Load(sandbox["TodoApi"]);
        Assert.Equal((200, "[]"), await web.GetAsync("/api/todoapi/todos"));
        using (var created = await web.Client.PostAsJsonAsync(new Uri("/api/todoapi/todos", UriKind.Relative), new { title = "Write tests" }))
        {
            Assert.Equal(201, (int)created.StatusCode);
            Assert.Equal("/api/todoapi/todos/1", created.Headers.Location?.AbsolutePath);
        }

        Assert.Equal((200, """{"id":1,"title":"Write tests","done":false}"""), await web.GetAsync("/api/todoapi/todos/1"));
        Assert.Equal(404, (await web.GetAsync("/api/todoapi/todos/2")).Status);

        var result = web.Plugins.Unload("TodoApi");

        Assert.Equal(404, (await web.GetAsync("/api/todoapi/todos")).Status);
        Assert.Equal((200, "host"), await web.GetAsync("/host"));
        await LeakAssert.CollectedAsync(result);
    }

    /// <summary>Collection must not depend on another request rebuilding the routing tables.</summary>
    [Fact]
    public async Task Plugin_is_collected_without_further_requests()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);
        Assert.Equal(200, (await web.GetAsync("/api/todoapi/todos")).Status);

        await LeakAssert.CollectedAsync(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>Handlers get plug-in services from a new scope per request and host services as well.</summary>
    [Fact]
    public async Task Each_request_gets_its_own_scope_of_the_plugin_container()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);

        var first = JsonSerializer.Deserialize<About>((await web.GetAsync("/api/todoapi/todos/about")).Body, JsonSerializerOptions.Web);
        var second = JsonSerializer.Deserialize<About>((await web.GetAsync("/api/todoapi/todos/about")).Body, JsonSerializerOptions.Web);

        Assert.Equal("TodoApi", first!.Plugin);
        Assert.NotEqual(first.Request, second!.Request);
        await LeakAssert.CollectedAsync(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>Plug-ins loaded before the endpoints are mapped are picked up.</summary>
    [Fact]
    public async Task Plugins_loaded_before_mapping_get_their_controllers()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync(beforeMap: host => host.Load(sandbox["TodoApi"]));

        Assert.Equal((200, "[]"), await web.GetAsync("/api/todoapi/todos"));
        await LeakAssert.CollectedAsync(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>After a reload the plug-in's controllers come back with fresh state.</summary>
    [Fact]
    public async Task Reloaded_plugin_serves_its_controllers_again()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);
        using (await web.Client.PostAsJsonAsync(new Uri("/api/todoapi/todos", UriKind.Relative), new { title = "Before reload" }))
        {
        }

        var reload = web.Plugins.Reload("TodoApi");

        Assert.Equal((200, "[]"), await web.GetAsync("/api/todoapi/todos"));
        await LeakAssert.CollectedAsync(reload.Unloaded);
        await LeakAssert.CollectedAsync(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>Conventions from MapPluginControllers apply to every plug-in controller, which carries its plug-in key.</summary>
    [Fact]
    public async Task Host_conventions_apply_to_plugin_controllers()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync(configureEndpoints: conventions => conventions.AddEndpointFilter(PluginHeaderFilter.InvokeAsync));
        web.Plugins.Load(sandbox["TodoApi"]);

        using (var response = await web.Client.GetAsync(new Uri("/api/todoapi/todos", UriKind.Relative)))
        {
            Assert.Equal("TodoApi", Assert.Single(response.Headers.GetValues(PluginHeaderFilter.HeaderName)));
        }

        await LeakAssert.CollectedAsync(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>AddPluginControllers needs AddSplicer.</summary>
    [Fact]
    public void AddPluginControllers_requires_AddSplicer()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddPluginControllers());
    }
}
