namespace EByte.Splicer.Tests;

/// <summary>Tests for <see cref="PluginHost.Inspect"/> and <see cref="PluginHost.InspectAll"/>.</summary>
[Collection(SerialTests.Name)]
public sealed class InspectionTests
{
    private const string SomeId = "3d1e4b2a-5c6f-4a7b-8c9d-0e1f2a3b4c5d";

    /// <summary>Inspecting reads the descriptor without loading the plug-in's assembly anywhere.</summary>
    [Fact]
    public void Inspect_loads_no_assembly()
    {
        using var pluginSandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(pluginSandbox.Root, "InspectOnly", PluginEmitter.Identity(SomeId, "Inspect.Only"));

        var pluginDescriptor = PluginHost.Inspect(folder);

        Assert.Equal("Inspect.Only", pluginDescriptor.Key);
        Assert.Equal(folder, pluginDescriptor.Directory);
        Assert.False(TestHost.IsAssemblyLoaded("InspectOnly"));
    }

    /// <summary>An unreadable folder throws, like loading it would.</summary>
    [Fact]
    public void Inspect_throws_for_an_unreadable_folder()
    {
        using var pluginSandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(pluginSandbox.Root, "NoIdentity", identityCustomAttributeBuilder: null);

        Assert.Throws<PluginException>(() => PluginHost.Inspect(folder));
        Assert.Throws<PluginException>(() => PluginHost.Inspect(Path.Combine(pluginSandbox.Root, "Missing")));
    }

    /// <summary>
    /// InspectAll lists every folder with DLLs, readable or not, loads nothing and skips folders
    /// without DLLs, like LoadAll.
    /// </summary>
    [Fact]
    public void InspectAll_reports_descriptors_and_errors_without_loading()
    {
        using var pluginSandbox = new PluginSandbox("Formatting");
        PluginEmitter.Emit(pluginSandbox.Root, "InspectAllGood", PluginEmitter.Identity(SomeId, "Inspect.Good"));
        var brokenFolder = Directory.CreateDirectory(Path.Combine(pluginSandbox.Root, "InspectAllBroken")).FullName;
        File.WriteAllText(Path.Combine(brokenFolder, "InspectAllBroken.dll"), "not a DLL");
        Directory.CreateDirectory(Path.Combine(pluginSandbox.Root, "Empty"));

        var inspections = PluginHost.InspectAll(pluginSandbox.Root).OrderBy(i => i.Directory, StringComparer.Ordinal).ToList();

        Assert.Equal(["Formatting", "InspectAllBroken", "InspectAllGood"], inspections.Select(i => Path.GetFileName(i.Directory)));
        Assert.Equal("Formatting", inspections[0].Descriptor?.Key);
        Assert.Null(inspections[0].Error);
        Assert.Null(inspections[1].Descriptor);
        Assert.Contains("not a valid DLL", inspections[1].Error, StringComparison.Ordinal);
        Assert.Equal("Inspect.Good", inspections[2].Descriptor?.Key);
        Assert.False(TestHost.IsAssemblyLoaded("InspectAllGood"));
    }
}
