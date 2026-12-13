namespace EByte.Splicer.AspNetCore.Tests;

/// <summary>Tests for the paths of <see cref="SplicerWebPluginAttribute"/>.</summary>
public sealed class WebPathTests
{
    /// <summary>Paths for wwwroot files must stay inside wwwroot; invalid ones are ignored.</summary>
    /// <param name="path">The path.</param>
    [Theory]
    [InlineData("")]
    [InlineData("../secret.js")]
    [InlineData("/index.js")]
    [InlineData("a/../../b.js")]
    [InlineData("%2e%2e/b.js")]
    [InlineData("a.js?x")]
    [InlineData("a#b.js")]
    [InlineData("c:a.js")]
    public void Paths_must_stay_inside_wwwroot(string path)
    {
        Assert.Null(PluginDescriptorWebExtensions.WebPath(path));
    }

    /// <summary>Backslashes become forward slashes, so the path can be put into a URL.</summary>
    [Fact]
    public void Backslashes_are_normalized()
    {
        Assert.Equal("img/icon.svg", PluginDescriptorWebExtensions.WebPath(@"img\icon.svg"));
    }
}
