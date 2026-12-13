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
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        Assert.Equal(404, (await web.GetAsync("/apps/todoapi/index.js")).Status);

        var descriptor = web.Plugins.Load(sandbox["TodoApi"]);
        Assert.Equal("index.js", descriptor.FrontendEntry);
        Assert.Equal("icon.svg", descriptor.Icon);
        Assert.Equal("To-do list", descriptor.DisplayName);
        using (var response = await web.Client.GetAsync(new Uri("/apps/todoapi/index.js", UriKind.Relative)))
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("text/javascript", response.Content.Headers.ContentType?.MediaType);
            Assert.True(response.Headers.CacheControl?.NoCache);
            Assert.NotNull(response.Headers.ETag);
            Assert.Contains("export", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        }

        Assert.Equal(200, (await web.GetAsync("/apps/TodoApi/icon.svg")).Status);

        var result = web.Plugins.Unload("TodoApi");

        Assert.Equal(404, (await web.GetAsync("/apps/todoapi/index.js")).Status);
        await LeakAssert.CollectedAsync(result);
    }

    /// <summary>A browser's cached copy is confirmed with 304 until the file changes; then the new file comes with a new tag.</summary>
    [Fact]
    public async Task ETag_changes_when_a_reload_brings_a_new_file()
    {
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);
        var tag = await GetETagAsync(web, null);

        Assert.Equal(HttpStatusCode.NotModified, await GetStatusAsync(web, tag));

        var file = Path.Combine(sandbox["TodoApi"], "wwwroot", "index.js");
        await File.WriteAllTextAsync(file, "export const name = 'new';");
        File.SetLastWriteTimeUtc(file, DateTime.UtcNow.AddMinutes(1));
        var reload = web.Plugins.Reload("TodoApi");

        Assert.Equal(HttpStatusCode.OK, await GetStatusAsync(web, tag));
        Assert.NotEqual(tag, await GetETagAsync(web, tag));
        await LeakAssert.CollectedAsync(reload.Unloaded);
        await LeakAssert.CollectedAsync(web.Plugins.Unload("TodoApi"));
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
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);
        File.WriteAllText(Path.Combine(sandbox["TodoApi"], "wwwroot", "data.unknown-type"), "x");

        Assert.Equal(404, (await web.GetAsync(path)).Status);
        Assert.Equal(404, (await web.GetAsync("/apps/todoapi/data.unknown-type")).Status);
        await LeakAssert.CollectedAsync(web.Plugins.Unload("TodoApi"));
    }

    private static async Task<EntityTagHeaderValue> GetETagAsync(WebTestHost web, EntityTagHeaderValue? ifNoneMatch)
    {
        using var response = await SendAsync(web, ifNoneMatch);
        return response.Headers.ETag!;
    }

    private static async Task<HttpStatusCode> GetStatusAsync(WebTestHost web, EntityTagHeaderValue ifNoneMatch)
    {
        using var response = await SendAsync(web, ifNoneMatch);
        return response.StatusCode;
    }

    private static Task<HttpResponseMessage> SendAsync(WebTestHost web, EntityTagHeaderValue? ifNoneMatch)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri("/apps/todoapi/index.js", UriKind.Relative));
        if (ifNoneMatch is not null)
        {
            request.Headers.IfNoneMatch.Add(ifNoneMatch);
        }

        return web.Client.SendAsync(request);
    }
}
