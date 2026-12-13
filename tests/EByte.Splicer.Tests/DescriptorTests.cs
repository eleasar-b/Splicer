
namespace EByte.Splicer.Tests;

/// <summary>Tests for reading plug-in metadata without a configuration file.</summary>
[Collection(SerialTests.Name)]
public sealed class DescriptorTests
{
    /// <summary>Contract assemblies are recognized by their attribute.</summary>
    [Fact]
    public void Contracts_are_detected_from_the_assembly_attribute()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");

        var pluginDescriptor = PluginDescriptor.Read(pluginSandbox["Greeter"]);

        Assert.Equal("Greeter", pluginDescriptor.Key);
        Assert.EndsWith("Greeter.dll", pluginDescriptor.AssemblyPath);
        Assert.Equal([new AssemblyIdentity("Greeter.Contracts", new Version(1, 2, 0, 0))], pluginDescriptor.Exports);
    }

    /// <summary>References to other plug-ins' contracts are found in the metadata.</summary>
    [Fact]
    public void Referenced_contracts_are_found_without_configuration()
    {
        using var pluginSandbox = new PluginSandbox("Shouter");

        var pluginDescriptor = PluginDescriptor.Read(pluginSandbox["Shouter"]);

        Assert.Empty(pluginDescriptor.Exports);
        Assert.Contains(new AssemblyIdentity("Greeter.Contracts", new Version(1, 2, 0, 0)), pluginDescriptor.References);
    }

    /// <summary>Two plug-ins may not ship the same contract assembly.</summary>
    [Fact]
    public void Two_plugins_shipping_the_same_contract_are_rejected()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        File.Copy(Path.Combine(pluginSandbox["Greeter"], "Greeter.Contracts.dll"), Path.Combine(pluginSandbox["Shouter"], "Greeter.Contracts.dll"));
        using var pluginHost = new PluginHost();

        var ex = Assert.Throws<PluginException>(() => pluginHost.LoadAll(pluginSandbox.Root));
        Assert.Contains("Greeter.Contracts", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A folder with neither an IPlugin implementation nor contracts is rejected.</summary>
    [Fact]
    public void Folder_without_plugin_or_contracts_is_rejected()
    {
        using var pluginSandbox = new PluginSandbox("Leaky");
        File.Delete(Path.Combine(pluginSandbox["Leaky"], "Leaky.dll"));
        File.Copy(typeof(DescriptorTests).Assembly.Location, Path.Combine(pluginSandbox["Leaky"], "Other.dll"));

        Assert.Throws<PluginException>(() => PluginDescriptor.Read(pluginSandbox["Leaky"]));
    }

    /// <summary>A folder with only contract assemblies is a contract package named after the folder.</summary>
    [Fact]
    public void Folder_with_only_contracts_is_a_contract_package()
    {
        using var pluginSandbox = new PluginSandbox("Formatting");

        var pluginDescriptor = PluginDescriptor.Read(pluginSandbox["Formatting"]);

        Assert.True(pluginDescriptor.IsContractPackage);
        Assert.Equal("Formatting", pluginDescriptor.Key);
        Assert.Equal(["Formatting.Contracts"], pluginDescriptor.Exports.Select(e => e.Name));
    }
}
