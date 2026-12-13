using System.Runtime.CompilerServices;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests;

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

    /// <summary>A plug-in that registers an open generic provides the closed extension points, with notifications.</summary>
    [Fact]
    public void Open_generic_registrations_are_extensions()
    {
        using var sandbox = new PluginSandbox();
        PluginEmitter.Emit(sandbox.Root, "Generic", PluginEmitter.Identity("3d2a8f41-5b6c-4d7e-8f90-a1b2c3d4e5f6", "Generic"));
        using var host = TestHost.Create();
        var sources = host.GetExtensions<IValueSource<string>>();
        var changes = new List<string>();
        void OnChanged(object? sender, ExtensionsChangedEventArgs e) => changes.Add($"{e.Change} {e.PluginKey}");
        sources.Changed += OnChanged;
        EmittedPluginServices.Registrations = s => s.AddSingleton(typeof(IValueSource<>), typeof(ValueSource<>));
        try
        {
            host.LoadAll(sandbox.Root);
        }
        finally
        {
            EmittedPluginServices.Registrations = null;
        }

        Assert.Equal(["open generic"], Names(sources));
        var result = host.Unload("Generic");
        sources.Changed -= OnChanged;

        Assert.Equal(["Added Generic", "Removed Generic"], changes);
        Assert.Empty(Names(sources));
        Assert.True(result.WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>An ObjectDisposedException from a plug-in's own service is reported, not taken for a stopped plug-in.</summary>
    [Fact]
    public void Disposed_object_in_a_plugin_service_is_reported()
    {
        using var sandbox = new PluginSandbox();
        PluginEmitter.Emit(sandbox.Root, "Broken", PluginEmitter.Identity("6f1e2d3c-4b5a-4968-8776-655443322110", "Broken"));
        using var host = TestHost.Create();
        EmittedPluginServices.Registrations = s => s.AddTransient<IValueSource<string>>(_ => throw new ObjectDisposedException("HttpClient"));
        try
        {
            host.LoadAll(sandbox.Root);
        }
        finally
        {
            EmittedPluginServices.Registrations = null;
        }

        var ex = Assert.Throws<ObjectDisposedException>(() => host.GetServices<IValueSource<string>>());

        Assert.Equal("HttpClient", ex.ObjectName);
        Assert.True(host.Unload("Broken").WaitForCollection(TestHost.CollectionTimeout));
    }

    /// <summary>
    /// A disposed container names itself IServiceProvider. LoadedPlugin.ResolveOwn relies on that to
    /// tell a plug-in unloaded mid-call from its own disposed objects; if this fails after a package
    /// update, adjust that catch.
    /// </summary>
    [Fact]
    public void Disposed_container_names_itself_IServiceProvider()
    {
        var root = new ServiceCollection().AddTransient<object>().BuildServiceProvider();
        var scope = root.CreateScope();
        root.Dispose();

        Assert.Equal(nameof(IServiceProvider), Assert.Throws<ObjectDisposedException>(() => root.CreateScope()).ObjectName);
        Assert.Equal(nameof(IServiceProvider), Assert.Throws<ObjectDisposedException>(() => scope.ServiceProvider.GetService<object>()).ObjectName);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<string> Names(IExtensions<IValueSource<string>> sources) => sources.GetAll().Select(s => s.Name).ToList();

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
