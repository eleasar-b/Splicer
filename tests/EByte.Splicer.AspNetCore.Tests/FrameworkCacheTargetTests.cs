using EByte.Splicer.AspNetCore.Caches;

namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>
/// Tests that the private framework internals the cache cleanup relies on still exist in this
/// ASP.NET Core version. If one fails, the cleanup silently does nothing for that cache.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class FrameworkCacheTargetTests
{
    /// <summary>Every process-wide cache and every MVC cache can be found.</summary>
    [Fact]
    public async Task All_cache_targets_resolve()
    {
        using var pluginSandbox = new PluginSandbox("TodoApi");
        await using var webTestHost = await WebTestHost.StartAsync();
        webTestHost.Plugins.Load(pluginSandbox["TodoApi"]);
        Assert.Equal(200, (await webTestHost.GetAsync("/api/todoapi/todos")).Status); // fills the caches

        Assert.Empty(PluginCacheCleanup.MissingFrameworkTargets());
        Assert.Empty(new MvcCaches(webTestHost.Services).MissingTargets());
    }
}
