using System.Net;
using System.Net.Http.Headers;

namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>Tests that plug-ins' wwwroot files are served while they are loaded.</summary>
[Collection(SerialTests.Name)]
public sealed class StaticFileTests
{
    /// <summary>The main scenario: a file is served, unload, 404, and the plug-in is gone from memory.</summary>
    [Fact]
    public async Task Files_are_served_until_unload_and_the_plugin_is_collected()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        Assert.Equal(404, (await webTestHost.GetAsync("/apps/todoapi/index.js")).Status);

        var pluginDescriptor = webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);
        Assert.Equal("index.js", pluginDescriptor.FrontendEntry);
        Assert.Equal("icon.svg", pluginDescriptor.Icon);
        Assert.Equal("To-do list", pluginDescriptor.DisplayName);
        using (var httpResponseMessage = await webTestHost.Client.GetAsync(new Uri("/apps/todoapi/index.js", UriKind.Relative)))
        {
            Assert.Equal(HttpStatusCode.OK, httpResponseMessage.StatusCode);
            Assert.Equal("text/javascript", httpResponseMessage.Content.Headers.ContentType?.MediaType);
            Assert.True(httpResponseMessage.Headers.CacheControl?.NoCache);
            Assert.NotNull(httpResponseMessage.Headers.ETag);
            Assert.Contains("export", await httpResponseMessage.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal(200, (await webTestHost.GetAsync("/apps/TodoApi/icon.svg")).Status);

        var unloadResult = webTestHost.Plugins.Unload("TodoApi");

        Assert.Equal(404, (await webTestHost.GetAsync("/apps/todoapi/index.js")).Status);
        await LeakAssert.CollectedAsync(unloadResult);
    }

    /// <summary>A browser's cached copy is confirmed with 304 until the file changes; then the new file comes with a new tag.</summary>
    [Fact]
    public async Task ETag_changes_when_a_reload_brings_a_new_file()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);
        var entityTagHeaderValue = await GetETagAsync(webTestHost, null);

        Assert.Equal(HttpStatusCode.NotModified, await GetStatusAsync(webTestHost, entityTagHeaderValue));

        var file = Path.Combine(pluginSandbox["TodoApi"], "wwwroot", "index.js");
        await File.WriteAllTextAsync(file, "export const name = 'new';");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        var reloadResult = webTestHost.Plugins.Reload("TodoApi");

        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(webTestHost, entityTagHeaderValue));
        Assert.NotEqual(entityTagHeaderValue, await GetETagAsync(webTestHost, entityTagHeaderValue));
        await LeakAssert.CollectedAsync(reloadResult.Unloaded);
        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    /// <summary>Paths outside wwwroot, missing files and unknown file types are not served.</summary>
    /// <param name="path">The request path.</param>
    [Theory]
    [InlineData("/apps/todoapi/..%2FTodoApi.dll")]
    [InlineData("/apps/todoapi/%2E%2E/TodoApi.dll")]
    [InlineData("/apps/todoapi/missing.js")]
    [InlineData("/apps/todoapi/")]
    [InlineData("/apps/other/index.js")]
    public async Task Only_existing_wwwroot_files_are_served(string path)
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);
        File.WriteAllText(Path.Combine(pluginSandbox["TodoApi"], "wwwroot", "data.unknown-type"), "x");

        Assert.Equal(404, (await webTestHost.GetAsync(path)).Status);
        Assert.Equal(404, (await webTestHost.GetAsync("/apps/todoapi/data.unknown-type")).Status);
        await LeakAssert.CollectedAsync(webTestHost.Plugins.Unload("TodoApi"));
    }

    private static async Task<EntityTagHeaderValue> GetETagAsync(WebTestHost webTestHost, EntityTagHeaderValue? ifNoneMatchEntityTagHeaderValue)
    {
        using var httpResponseMessage = await SendAsync(webTestHost, ifNoneMatchEntityTagHeaderValue);
        return httpResponseMessage.Headers.ETag!;
    }

    private static async Task<HttpStatusCode> GetStatusAsync(WebTestHost webTestHost, EntityTagHeaderValue ifNoneMatchEntityTagHeaderValue)
    {
        using var httpResponseMessage = await SendAsync(webTestHost, ifNoneMatchEntityTagHeaderValue);
        return httpResponseMessage.StatusCode;
    }

    private static Task<HttpResponseMessage> SendAsync(WebTestHost webTestHost, EntityTagHeaderValue? ifNoneMatchEntityTagHeaderValue)
    {
        using var httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, new Uri("/apps/todoapi/index.js", UriKind.Relative));
        if (ifNoneMatchEntityTagHeaderValue is not null)
        {
            httpRequestMessage.Headers.IfNoneMatch.Add(ifNoneMatchEntityTagHeaderValue);
        }

        return webTestHost.Client.SendAsync(httpRequestMessage);
    }
}
