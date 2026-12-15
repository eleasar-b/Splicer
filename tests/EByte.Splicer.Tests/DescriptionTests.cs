using System.Reflection;
using System.Reflection.Emit;

namespace EByte.Splicer.Tests;

/// <summary>Tests for <see cref="PluginDescriptor.Description"/> and <see cref="PluginDescriptor.Authors"/>.</summary>
[Collection(SerialTests.Name)]
public sealed class DescriptionTests
{
    private const string SomeId = "6f0c6c55-6d0a-4c8e-9a51-2a3c1f6b8e01";

    /// <summary>Values set on the attribute win over the assembly attributes.</summary>
    [Fact]
    public void Attribute_values_win_over_assembly_attributes()
    {
        using var pluginSandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(
            pluginSandbox.Root,
            "Postgres",
            PluginEmitter.Identity(SomeId, "EByte.Postgres", ("Description", "Stores data in PostgreSQL."), ("Authors", "Jane Doe, John Doe")),
            null,
            AssemblyAttribute<AssemblyDescriptionAttribute>("From the project file"),
            AssemblyAttribute<AssemblyCompanyAttribute>("ACME"));

        var pluginDescriptor = PluginHost.Inspect(folder);

        Assert.Equal("Stores data in PostgreSQL.", pluginDescriptor.Description);
        Assert.Equal("Jane Doe, John Doe", pluginDescriptor.Authors);
    }

    /// <summary>Without values on the attribute, the assembly's description and company are used.</summary>
    [Fact]
    public void Assembly_description_and_company_are_the_fallback()
    {
        using var pluginSandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(
            pluginSandbox.Root,
            "Postgres",
            PluginEmitter.Identity(SomeId, "EByte.Postgres"),
            null,
            AssemblyAttribute<AssemblyDescriptionAttribute>("Stores data in PostgreSQL."),
            AssemblyAttribute<AssemblyCompanyAttribute>("ACME"));

        var pluginDescriptor = PluginHost.Inspect(folder);

        Assert.Equal("Stores data in PostgreSQL.", pluginDescriptor.Description);
        Assert.Equal("ACME", pluginDescriptor.Authors);
    }

    /// <summary>A company equal to the assembly name is the .NET SDK's default and is not an author.</summary>
    [Fact]
    public void Company_equal_to_the_assembly_name_is_ignored()
    {
        using var pluginSandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(
            pluginSandbox.Root,
            "Postgres",
            PluginEmitter.Identity(SomeId, "EByte.Postgres"),
            null,
            AssemblyAttribute<AssemblyCompanyAttribute>("Postgres"));

        var pluginDescriptor = PluginHost.Inspect(folder);

        Assert.Null(pluginDescriptor.Description);
        Assert.Null(pluginDescriptor.Authors);
    }

    /// <summary><c>&lt;Description&gt;</c> and <c>&lt;Authors&gt;</c> in the project file are enough.</summary>
    [Fact]
    public void Project_file_properties_are_read()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");

        var pluginDescriptor = PluginHost.Inspect(pluginSandbox["Greeter"]);

        Assert.Equal("Greeter", pluginDescriptor.Key);
        Assert.Equal("Greeter.Contracts", Assert.Single(pluginDescriptor.Exports).Name);
        Assert.Equal("Greets people by name.", pluginDescriptor.Description);
        Assert.Equal("Jane Doe, John Doe", pluginDescriptor.Authors);
    }

    /// <summary>A project that sets neither property has no description and no authors, not its assembly name.</summary>
    [Fact]
    public void Project_without_properties_has_neither()
    {
        using var pluginSandbox = new PluginSandbox("Shouter");

        var pluginDescriptor = PluginHost.Inspect(pluginSandbox["Shouter"]);

        Assert.Null(pluginDescriptor.Description);
        Assert.Null(pluginDescriptor.Authors);
    }

    /// <summary>A contract package has neither.</summary>
    [Fact]
    public void Contract_package_has_neither()
    {
        using var pluginSandbox = new PluginSandbox("Formatting");

        var pluginDescriptor = PluginHost.Inspect(pluginSandbox["Formatting"]);

        Assert.True(pluginDescriptor.IsContractPackage);
        Assert.Null(pluginDescriptor.Description);
        Assert.Null(pluginDescriptor.Authors);
    }

    private static CustomAttributeBuilder AssemblyAttribute<TAttribute>(string value)
        where TAttribute : Attribute
    {
        return new CustomAttributeBuilder(typeof(TAttribute).GetConstructor([typeof(string)])!, [value]);
    }
}
