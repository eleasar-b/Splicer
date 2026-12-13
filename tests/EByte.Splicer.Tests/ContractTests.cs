using EByte.Splicer.Loading;

namespace EByte.Splicer.Tests;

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
    {
        Assert.Equal(expected, ContractVersionPolicy.IsCompatible(Version.Parse(provided), Version.Parse(referenced)));
    }

    /// <summary>A plug-in built against an incompatible contract version is skipped on load; the others load.</summary>
    [Fact]
    public void Plugin_built_against_other_major_version_is_rejected()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "ShouterV2");
        using var pluginHost = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => pluginHost.LoadAll(pluginSandbox.Root));

        Assert.Contains("Greeter.Contracts 2.0.0.0", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Greeter.Contracts 1.2.0.0", ex.Message, StringComparison.Ordinal);
        Assert.Equal(["Greeter"], ex.Loaded.Select(p => p.Key));
        Assert.Equal(["Greeter"], pluginHost.Plugins.Select(p => p.Key));
    }

    /// <summary>A plug-in that depends on one with a missing dependency is skipped too; unrelated plug-ins load.</summary>
    [Fact]
    public void Dependent_of_a_plugin_with_a_missing_dependency_is_skipped()
    {
        using var pluginSandbox = new PluginSandbox("Pipeline", "LoudGreeter", "Greeter", "Faulty");
        // Pipeline ships the Greeter contract, so LoudGreeter depends on it; Pipeline misses the Formatting package
        File.Move(Path.Combine(pluginSandbox["Greeter"], "Greeter.Contracts.dll"), Path.Combine(pluginSandbox["Pipeline"], "Greeter.Contracts.dll"));
        Directory.Delete(pluginSandbox["Greeter"], recursive: true);
        using var pluginHost = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => pluginHost.LoadAll(pluginSandbox.Root));

        Assert.Contains("Plug-in 'Pipeline' references 'Formatting.Contracts", ex.Message, StringComparison.Ordinal);
        Assert.Contains("Plug-in 'LoudGreeter' was not loaded because 'Pipeline' failed.", ex.Message, StringComparison.Ordinal);
        Assert.Equal(["Faulty"], ex.Loaded.Select(p => p.Key));
        Assert.Equal(["Faulty"], pluginHost.Plugins.Select(p => p.Key));
    }

    /// <summary>Several plug-ins implement the same contract from a contract package.</summary>
    [Fact]
    public void Several_plugins_implement_a_shared_contract_package()
    {
        using var pluginSandbox = new PluginSandbox("Formatting", "UpperCase", "Reverse");
        using var pluginHost = TestHost.Create();

        pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal("Formatting", pluginHost.Plugins[0].Key);
        Assert.Equal(["ABC", "cba"], RunAll(pluginHost, "abc").Order(StringComparer.Ordinal));
    }

    /// <summary>Unloading a contract package unloads all implementers and frees everything.</summary>
    [Fact]
    public void Unloading_a_contract_package_unloads_all_implementers()
    {
        using var pluginSandbox = new PluginSandbox("Formatting", "UpperCase", "Reverse");
        using var pluginHost = TestHost.Create();
        pluginHost.LoadAll(pluginSandbox.Root);
        RunAll(pluginHost, "abc");

        var unloadResult = pluginHost.Unload("Formatting");

        Assert.Equal(3, unloadResult.UnloadedPlugins.Count);
        Assert.Equal("Formatting", unloadResult.UnloadedPlugins[^1]);
        Assert.True(unloadResult.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", unloadResult.StillAlive));
        Assert.False(TestHost.IsAssemblyLoaded("Formatting.Contracts"));
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static List<string> RunAll(PluginHost pluginHost, string input)
    {
        return pluginHost.GetServices<Samples.HostContracts.ICommand>().Select(c => c.Execute(input)).ToList();
    }
}
