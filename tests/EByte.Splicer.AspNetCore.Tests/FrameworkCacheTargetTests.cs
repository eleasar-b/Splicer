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
        using var sandbox = new PluginSandbox("TodoApi");
        await using var web = await WebTestHost.StartAsync();
        web.Plugins.Load(sandbox["TodoApi"]);
        Assert.Equal(200, (await web.GetAsync("/api/todoapi/todos")).Status); // fills the caches

        Assert.Empty(FrameworkCaches.MissingTargets());
        Assert.Empty(new MvcCaches(web.Services).MissingTargets());
    }
}
