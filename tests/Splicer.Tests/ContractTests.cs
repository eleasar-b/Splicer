namespace Splicer.Tests;

/// <summary>Tests for contract versions and contract packages.</summary>
[Collection(SerialTests.Name)]
public sealed class ContractTests
{
    /// <summary>The version rule: same major version, provided version not lower than referenced.</summary>
    /// <param name="provided">The version the exporter ships.</param>
    /// <param name="referenced">The version the consumer was built against.</param>
    /// <param name="expected">Whether they are compatible.</param>
    [Theory]
    [InlineData("1.2.0.0", "1.2.0.0", true)]
    [InlineData("1.3.0.0", "1.2.0.0", true)]
    [InlineData("1.2.0.0", "1.3.0.0", false)]
    [InlineData("2.0.0.0", "1.2.0.0", false)]
    [InlineData("1.2.0.0", "2.0.0.0", false)]
    public void Contract_version_policy(string provided, string referenced, bool expected)
        => Assert.Equal(expected, ContractVersionPolicy.IsCompatible(Version.Parse(provided), Version.Parse(referenced)));

    /// <summary>A plug-in built against an incompatible contract version is skipped on load; the others load.</summary>
    [Fact]
    public void Plugin_built_against_other_major_version_is_rejected()
    {
        using var sandbox = new PluginSandbox("Greeter", "ShouterV2");
        using var host = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => host.LoadAll(sandbox.Root));

        Assert.Contains("Greeter.Contracts 2.0.0.0", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Greeter.Contracts 1.2.0.0", ex.Message, StringComparison.Ordinal);
        Assert.Equal(["Greeter"], ex.Loaded.Select(p => p.Key));
        Assert.Equal(["Greeter"], host.Plugins.Select(p => p.Key));
    }

    /// <summary>Several plug-ins implement the same contract from a contract package.</summary>
    [Fact]
    public void Several_plugins_implement_a_shared_contract_package()
    {
        using var sandbox = new PluginSandbox("Formatting", "UpperCase", "Reverse");
        using var host = TestHost.Create();

        host.LoadAll(sandbox.Root);

        Assert.Equal("Formatting", host.Plugins[0].Key);
        Assert.Equal(["ABC", "cba"], RunAll(host, "abc").Order(StringComparer.Ordinal));
    }

    /// <summary>Unloading a contract package unloads all implementers and frees everything.</summary>
    [Fact]
    public void Unloading_a_contract_package_unloads_all_implementers()
    {
        using var sandbox = new PluginSandbox("Formatting", "UpperCase", "Reverse");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        RunAll(host, "abc");

        var result = host.Unload("Formatting");

        Assert.Equal(3, result.UnloadedPlugins.Count);
        Assert.Equal("Formatting", result.UnloadedPlugins[^1]);
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", result.StillAlive));
        Assert.False(TestHost.IsAssemblyLoaded("Formatting.Contracts"));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static List<string> RunAll(PluginHost host, string input)
        => host.GetServices<Samples.HostContracts.ICommand>().Select(c => c.Execute(input)).ToList();
}
