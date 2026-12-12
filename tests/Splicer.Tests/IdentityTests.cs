namespace Splicer.Tests;

/// <summary>Tests for the plug-in id and key from <see cref="SplicerPluginAttribute"/>.</summary>
[Collection(SerialTests.Name)]
public sealed class IdentityTests
{
    private const string SomeId = "6f0c6c55-6d0a-4c8e-9a51-2a3c1f6b8e01";
    private const string OtherId = "0b9a3f1e-2c4d-4e5f-8a6b-7c8d9e0f1a2b";

    /// <summary>Id, key and metadata are read from the attribute, with defaults for what is not set.</summary>
    [Fact]
    public void Identity_and_metadata_come_from_the_attribute()
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Postgres", PluginEmitter.Identity(SomeId, "EByte.Postgres", ("Icon", @"img\icon.svg"), ("FrontendEntry", "index.js")));

        var descriptor = PluginDescriptor.Read(folder);

        Assert.Equal(Guid.Parse(SomeId), descriptor.Id);
        Assert.Equal("EByte.Postgres", descriptor.Key);
        Assert.Equal("EByte.Postgres", descriptor.DisplayName);
        Assert.Equal("1.2.3.0", descriptor.Version);
        Assert.Equal("img/icon.svg", descriptor.Icon);
        Assert.Equal("index.js", descriptor.FrontendEntry);
    }

    /// <summary>Display name and version can be set explicitly.</summary>
    [Fact]
    public void Display_name_and_version_can_be_set()
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Postgres", PluginEmitter.Identity(SomeId, "EByte.Postgres", ("DisplayName", "PostgreSQL"), ("Version", "2.0.0-beta")));

        var descriptor = PluginDescriptor.Read(folder);

        Assert.Equal("PostgreSQL", descriptor.DisplayName);
        Assert.Equal("2.0.0-beta", descriptor.Version);
    }

    /// <summary>The build metadata that the SDK appends to the informational version is dropped.</summary>
    [Fact]
    public void Version_drops_build_metadata()
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Postgres", PluginEmitter.Identity(SomeId, "EByte.Postgres"), "2.1.0-beta+0123abcd");

        Assert.Equal("2.1.0-beta", PluginDescriptor.Read(folder).Version);
    }

    /// <summary>A plug-in built for Splicer 0.1 (id only, no key) gets a hint to the new attribute.</summary>
    [Fact]
    public void Attribute_from_version_0_1_gets_a_hint()
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Old", PluginEmitter.Identity("Old", null));

        var ex = Assert.Throws<PluginException>(() => PluginDescriptor.Read(folder));
        Assert.Contains("Splicer 0.1", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Two files with the same assembly name, such as a backup copy, are reported as such.</summary>
    [Fact]
    public void Two_files_with_the_same_assembly_are_rejected()
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Plugin", PluginEmitter.Identity(SomeId, "Plugin"));
        File.Copy(Path.Combine(folder, "Plugin.dll"), Path.Combine(folder, "Plugin.old.dll"));

        var ex = Assert.Throws<PluginException>(() => PluginDescriptor.Read(folder));
        Assert.Contains("Plugin.old.dll", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A loaded folder is skipped by <see cref="PluginHost.LoadAll"/> even after a new release in it
    /// changed its key; new folders are loaded.
    /// </summary>
    [Fact]
    public void LoadAll_skips_loaded_folders_whose_key_changed()
    {
        using var sandbox = new PluginSandbox();
        PluginEmitter.Emit(sandbox.Root, "A", PluginEmitter.Identity(SomeId, "First"));
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        PluginEmitter.Emit(sandbox.Root, "A", PluginEmitter.Identity(SomeId, "Renamed"));
        PluginEmitter.Emit(sandbox.Root, "B", PluginEmitter.Identity(OtherId, "Second"));

        var loaded = host.LoadAll(sandbox.Root);

        Assert.Equal(["Second"], loaded.Select(p => p.Key));
        Assert.Equal(["First", "Second"], host.Plugins.Select(p => p.Key));
    }

    /// <summary>Every plug-in needs the attribute.</summary>
    [Fact]
    public void Plugin_without_attribute_is_rejected()
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Anonymous", identity: null);

        var ex = Assert.Throws<PluginException>(() => PluginDescriptor.Read(folder));
        Assert.Contains("[assembly: SplicerPlugin(", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>Keys must follow the documented pattern.</summary>
    /// <param name="key">The key.</param>
    /// <param name="valid">Whether it is valid.</param>
    [Theory]
    [InlineData("EByte.Postgres", true)]
    [InlineData("a", true)]
    [InlineData("A1.b2.C3", true)]
    [InlineData("", false)]
    [InlineData("1abc", false)]
    [InlineData("a..b", false)]
    [InlineData("a.", false)]
    [InlineData(".a", false)]
    [InlineData("a-b", false)]
    [InlineData("a_b", false)]
    [InlineData("a/b", false)]
    [InlineData("Ä", false)]
    [InlineData("a\n", false)]
    public void Keys_are_validated(string key, bool valid)
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Plugin", PluginEmitter.Identity(SomeId, key));

        if (valid)
        {
            Assert.Equal(key, PluginDescriptor.Read(folder).Key);
        }
        else
        {
            Assert.Contains("key", Assert.Throws<PluginException>(() => PluginDescriptor.Read(folder)).Message, StringComparison.Ordinal);
        }
    }

    /// <summary>Keys longer than 64 characters are rejected.</summary>
    [Fact]
    public void Long_keys_are_rejected()
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Plugin", PluginEmitter.Identity(SomeId, new string('a', 65)));

        Assert.Throws<PluginException>(() => PluginDescriptor.Read(folder));
    }

    /// <summary>The id must be a GUID other than all zeros.</summary>
    /// <param name="id">The id.</param>
    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void Ids_are_validated(string id)
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Plugin", PluginEmitter.Identity(id, "Plugin"));

        Assert.Throws<PluginException>(() => PluginDescriptor.Read(folder));
    }

    /// <summary>Paths for wwwroot files must stay inside wwwroot.</summary>
    /// <param name="path">The path.</param>
    [Theory]
    [InlineData("../secret.js")]
    [InlineData("/index.js")]
    [InlineData("a/../../b.js")]
    [InlineData("%2e%2e/b.js")]
    [InlineData("a.js?x")]
    [InlineData("a#b.js")]
    [InlineData("c:a.js")]
    public void Web_paths_must_stay_inside_wwwroot(string path)
    {
        using var sandbox = new PluginSandbox();
        var folder = PluginEmitter.Emit(sandbox.Root, "Plugin", PluginEmitter.Identity(SomeId, "Plugin", ("FrontendEntry", path)));

        Assert.Throws<PluginException>(() => PluginDescriptor.Read(folder));
    }

    /// <summary>Two folders with the same key, in any casing, are rejected before anything is loaded.</summary>
    [Fact]
    public void Same_key_twice_is_rejected()
    {
        using var sandbox = new PluginSandbox();
        PluginEmitter.Emit(sandbox.Root, "A", PluginEmitter.Identity(SomeId, "Same.Key"));
        PluginEmitter.Emit(sandbox.Root, "B", PluginEmitter.Identity(OtherId, "same.key"));
        using var host = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => host.LoadAll(sandbox.Root));
        Assert.Contains("key", ex.Message, StringComparison.Ordinal);
        Assert.Empty(host.Plugins);
    }

    /// <summary>Two folders with the same id are rejected before anything is loaded.</summary>
    [Fact]
    public void Same_id_twice_is_rejected()
    {
        using var sandbox = new PluginSandbox();
        PluginEmitter.Emit(sandbox.Root, "A", PluginEmitter.Identity(SomeId, "First"));
        PluginEmitter.Emit(sandbox.Root, "B", PluginEmitter.Identity(SomeId.ToUpperInvariant(), "Second"));
        using var host = TestHost.Create();

        var ex = Assert.Throws<PluginException>(() => host.LoadAll(sandbox.Root));
        Assert.Contains(SomeId, ex.Message, StringComparison.Ordinal);
        Assert.Empty(host.Plugins);
    }

    /// <summary>A plug-in whose key is already loaded is rejected.</summary>
    [Fact]
    public void Key_of_a_loaded_plugin_is_rejected()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = TestHost.Create();
        host.Load(sandbox["Greeter"]);
        var folder = PluginEmitter.Emit(sandbox.Root, "Impostor", PluginEmitter.Identity(SomeId, "GREETER"));

        var ex = Assert.Throws<PluginException>(() => host.Load(folder));
        Assert.Contains("key", ex.Message, StringComparison.Ordinal);
    }

    /// <summary>A plug-in whose id is already loaded under another key is rejected.</summary>
    [Fact]
    public void Id_of_a_loaded_plugin_is_rejected()
    {
        using var sandbox = new PluginSandbox("Greeter");
        using var host = TestHost.Create();
        var greeter = host.Load(sandbox["Greeter"]);
        var folder = PluginEmitter.Emit(sandbox.Root, "Renamed", PluginEmitter.Identity(greeter.Id.ToString(), "Renamed"));

        var ex = Assert.Throws<PluginException>(() => host.Load(folder));
        Assert.Contains(greeter.Id.ToString(), ex.Message, StringComparison.Ordinal);
    }
}
