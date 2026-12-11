namespace Splicer.Tests;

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

        Assert.Equal("Greeter", descriptor.Id);
        Assert.EndsWith("Greeter.dll", descriptor.AssemblyPath);
        Assert.Equal(["Greeter.Contracts"], descriptor.Exports);
    }

    /// <summary>References to other plug-ins' contracts are found in the metadata.</summary>
    [Fact]
    public void Referenced_contracts_are_found_without_configuration()
    {
        using var sandbox = new PluginSandbox("Shouter");

        var descriptor = PluginDescriptor.Read(sandbox["Shouter"]);

        Assert.Empty(descriptor.Exports);
        Assert.Contains("Greeter.Contracts", descriptor.References);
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

    /// <summary>A folder without an IPlugin implementation is rejected.</summary>
    [Fact]
    public void Folder_without_plugin_is_rejected()
    {
        using var sandbox = new PluginSandbox("Greeter");
        File.Delete(Path.Combine(sandbox["Greeter"], "Greeter.dll"));

        Assert.Throws<PluginException>(() => PluginDescriptor.Read(sandbox["Greeter"]));
    }
}
