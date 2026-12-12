using Microsoft.AspNetCore.Http;
using System.Net.Http.Json;

namespace Splicer.AspNetCore.Tests;

/// <summary>Tests that plug-ins add endpoints to an ASP.NET Core application and take them away again.</summary>
[Collection(SerialTests.Name)]
public sealed class EndpointTests
{
    /// <summary>The main scenario: load, call, unload, 404, and the plug-in is gone from memory.</summary>
    [Fact]
    public async Task Plugin_endpoints_work_until_unload_and_the_plugin_is_collected()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        Assert.Equal(404, (await web.GetAsync("/todos")).Status);

        web.Plugins.Load(sandbox["TodoApi"]);
        Assert.Equal((200, "[]"), await web.GetAsync("/todos"));
        using (var created = await web.Client.PostAsJsonAsync(new Uri("/todos", UriKind.Relative), new { title = "Write tests" }))
        {
            Assert.Equal(201, (int)created.StatusCode);
            Assert.Equal("/todos/1", created.Headers.Location?.OriginalString);
        }

        Assert.Equal((200, """{"id":1,"title":"Write tests","done":false}"""), await web.GetAsync("/todos/1"));
        Assert.Equal(404, (await web.GetAsync("/todos/2")).Status);

        var result = web.Plugins.Unload("TodoApi");

        Assert.Equal(404, (await web.GetAsync("/todos")).Status);
        Assert.Equal((200, "host"), await web.GetAsync("/host"));
        AssertCollected(result);
    }

    /// <summary>Collection must not depend on another request rebuilding the routing tables.</summary>
    [Fact]
    public async Task Plugin_is_collected_without_further_requests()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);
        Assert.Equal(200, (await web.GetAsync("/todos")).Status);

        AssertCollected(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>Handlers get plug-in services from a new scope per request and host services as well.</summary>
    [Fact]
    public async Task Each_request_gets_its_own_scope_of_the_plugin_container()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);

        var first = await web.Client.GetFromJsonAsync<About>(new Uri("/todos/about", UriKind.Relative));
        var second = await web.Client.GetFromJsonAsync<About>(new Uri("/todos/about", UriKind.Relative));

        Assert.Equal("TodoApi", first!.Plugin);
        Assert.NotEqual(first.Request, second!.Request);
        AssertCollected(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>Plug-ins loaded before the endpoints are mapped are picked up.</summary>
    [Fact]
    public async Task Plugins_loaded_before_mapping_get_their_endpoints()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync(beforeMap: host => host.Load(sandbox["TodoApi"]));

        Assert.Equal((200, "[]"), await web.GetAsync("/todos"));
        AssertCollected(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>After a reload the plug-in's endpoints come back with fresh state.</summary>
    [Fact]
    public async Task Reloaded_plugin_serves_its_endpoints_again()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);
        using (await web.Client.PostAsJsonAsync(new Uri("/todos", UriKind.Relative), new { title = "Before reload" }))
        {
        }

        var reload = web.Plugins.Reload("TodoApi");

        Assert.Equal((200, "[]"), await web.GetAsync("/todos"));
        AssertCollected(reload.Unloaded);
        AssertCollected(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>Conventions from MapPluginEndpoints apply to every plug-in endpoint, which carries its plug-in id.</summary>
    [Fact]
    public async Task Host_conventions_apply_to_plugin_endpoints()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync(configureEndpoints: conventions => conventions.AddEndpointFilter(PluginHeaderFilter.InvokeAsync));
        web.Plugins.Load(sandbox["TodoApi"]);

        using (var response = await web.Client.GetAsync(new Uri("/todos", UriKind.Relative)))
        {
            Assert.Equal("TodoApi", Assert.Single(response.Headers.GetValues(PluginHeaderFilter.HeaderName)));
        }

        AssertCollected(web.Plugins.Unload("TodoApi"));
    }

    /// <summary>AddPluginEndpoints needs AddSplicer.</summary>
    [Fact]
    public void AddPluginEndpoints_requires_AddSplicer()
    {
        var services = new Microsoft.Extensions.DependencyInjection.ServiceCollection();
        Assert.Throws<InvalidOperationException>(() => services.AddPluginEndpoints());
    }

    private static void AssertCollected(UnloadResult result)
    {
        if (!result.WaitForCollection(WebTestHost.CollectionTimeout))
        {
            Assert.Fail(string.Join(Environment.NewLine, result.DiagnoseLeaks()));
        }
    }
}
