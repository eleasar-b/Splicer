
namespace EByte.Splicer.Tests;

/// <summary>Tests for reading plug-in metadata without a configuration file.</summary>
[Collection(SerialTests.Name)]
public sealed class DescriptorTests
{
    /// <summary>Contract assemblies are recognized by their attribute.</summary>
    [Fact]
    public void Contracts_are_detected_from_the_assembly_attribute()
    {
        using var sandbox = new PluginSandbox("Greeter");

        var descriptor = PluginDescriptor.Read(sandbox["Greeter"]);

        Assert.Equal("Greeter", descriptor.Key);
        Assert.EndsWith("Greeter.dll", descriptor.AssemblyPath);
        Assert.Equal([new AssemblyIdentity("Greeter.Contracts", new Version(1, 2, 0, 0))], descriptor.Exports);
    }

    /// <summary>References to other plug-ins' contracts are found in the metadata.</summary>
    [Fact]
    public void Referenced_contracts_are_found_without_configuration()
    {
        using var sandbox = new PluginSandbox("Shouter");

        var descriptor = PluginDescriptor.Read(sandbox["Shouter"]);

        Assert.Empty(descriptor.Exports);
        Assert.Contains(new AssemblyIdentity("Greeter.Contracts", new Version(1, 2, 0, 0)), descriptor.References);
    }

    /// <summary>Two plug-ins may not ship the same contract assembly.</summary>
    [Fact]
    public void Two_plugins_shipping_the_same_contract_are_rejected()
    {
        using var sandbox = new PluginSandbox("Greeter", "Shouter");
        File.Copy(Path.Combine(sandbox["Greeter"], "Greeter.Contracts.dll"), Path.Combine(sandbox["Shouter"], "Greeter.Contracts.dll"));
        using var host = new PluginHost();

        var ex = Assert.Throws<PluginException>(() => host.LoadAll(sandbox.Root));
        Assert.Contains("Greeter.Contracts", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A folder with neither an IPlugin implementation nor contracts is rejected.</summary>
    [Fact]
    public void Folder_without_plugin_or_contracts_is_rejected()
    {
        using var sandbox = new PluginSandbox("Leaky");
        File.Delete(Path.Combine(sandbox["Leaky"], "Leaky.dll"));
        File.Copy(typeof(DescriptorTests).Assembly.Location, Path.Combine(sandbox["Leaky"], "Other.dll"));

        Assert.Throws<PluginException>(() => PluginDescriptor.Read(sandbox["Leaky"]));
    }

    /// <summary>A folder with only contract assemblies is a contract package named after the folder.</summary>
    [Fact]
    public void Folder_with_only_contracts_is_a_contract_package()
    {
        using var sandbox = new PluginSandbox("Formatting");

        var descriptor = PluginDescriptor.Read(sandbox["Formatting"]);

        Assert.True(descriptor.IsContractPackage);
        Assert.Equal("Formatting", descriptor.Key);
        Assert.Equal(["Formatting.Contracts"], descriptor.Exports.Select(e => e.Name));
    }
}
