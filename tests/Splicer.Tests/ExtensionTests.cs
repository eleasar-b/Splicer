using System.Runtime.CompilerServices;
using Samples.HostContracts;

namespace Splicer.Tests;

/// <summary>Tests for <see cref="IExtensions{T}"/>: dynamic, unload-safe access to all implementers.</summary>
[Collection(SerialTests.Name)]
public sealed class ExtensionTests
{
    /// <summary>A consumer uses all implementers without depending on them and is told about changes.</summary>
    [Fact]
    public void Consumer_sees_implementers_come_and_go()
    {
        using var sandbox = new PluginSandbox("Formatting", "Pipeline", "UpperCase", "Reverse");
        using var host = TestHost.Create();
        host.Load(sandbox["Formatting"]);
        host.Load(sandbox["Pipeline"]);
        host.Load(sandbox["UpperCase"]);
        host.Load(sandbox["Reverse"]);

        Assert.Equal("CBA", Run(host, "abc"));

        var result = host.Unload("UpperCase");

        Assert.Equal(["UpperCase"], result.UnloadedPlugins);
        Assert.Equal("cba", Run(host, "abc"));
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", result.StillAlive));

        host.Load(sandbox["UpperCase"]);

        Assert.Equal("CBA", Run(host, "abc"));
        Assert.Equal(["Added UpperCase", "Added Reverse", "Removed UpperCase", "Added UpperCase"], Changes(host));
    }

    /// <summary>A consumer that never removes its handler is still collected; Splicer removes it.</summary>
    [Fact]
    public void Unloading_everything_frees_consumer_and_implementers()
    {
        using var sandbox = new PluginSandbox("Formatting", "Pipeline", "UpperCase", "Reverse");
        using var host = TestHost.Create();
        host.LoadAll(sandbox.Root);
        Run(host, "abc");

        var result = host.Unload("Formatting");

        Assert.Equal(4, result.UnloadedPlugins.Count);
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout), "Still in memory: " + string.Join(", ", result.StillAlive));
        Assert.False(TestHost.IsAssemblyLoaded("Pipeline"));
    }

    /// <summary>The host gets a live view on extension points from shared assemblies, too.</summary>
    [Fact]
    public void Host_view_notifies_and_lists_current_implementations()
    {
        using var sandbox = new PluginSandbox("Formatting", "UpperCase", "Reverse");
        using var host = TestHost.Create();
        var commands = host.GetExtensions<ICommand>();
        var changes = new List<string>();
        void OnChanged(object? sender, ExtensionsChangedEventArgs e) => changes.Add($"{e.Change} {e.PluginKey}");
        commands.Changed += OnChanged;

        host.LoadAll(sandbox.Root);
        Assert.Equal(2, Count(commands));
        var result = host.Unload("Reverse");
        commands.Changed -= OnChanged;
        Assert.Equal(["ABC"], RunCommands(commands, "abc"));
        host.Unload("UpperCase");

        Assert.Equal(2, changes.Count(c => c.StartsWith("Added", StringComparison.Ordinal)));
        Assert.Equal(["Removed Reverse"], changes.Where(c => c.StartsWith("Removed", StringComparison.Ordinal)));
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string Run(PluginHost host, string input) => host.GetService<IPipeline>()!.Run(input);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static IReadOnlyList<string> Changes(PluginHost host) => host.GetService<IPipeline>()!.Changes;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Count(IExtensions<ICommand> commands) => commands.GetAll().Count;

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<string> RunCommands(IExtensions<ICommand> commands, string input)
        => commands.GetAll().Select(c => c.Execute(input)).ToList();
}
