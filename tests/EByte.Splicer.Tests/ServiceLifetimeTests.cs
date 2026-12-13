using System.Reflection;
using System.Runtime.CompilerServices;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.DependencyInjection;

namespace EByte.Splicer.Tests;

/// <summary>Tests for the lifetimes and the ownership of forwarded services.</summary>
[Collection(SerialTests.Name)]
public sealed class ServiceLifetimeTests
{
    /// <summary>A closed registration is forwarded as itself, not as the instance of an open generic of the same type.</summary>
    [Fact]
    public void Closed_registration_is_forwarded_next_to_an_open_generic()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        var closed = new ValueSource<int> { Name = "closed" };
        using var serviceProvider = TestHost.CreateProvider(
            s => s.AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello"))
                .AddSingleton<IValueSource<int>>(closed)
                .AddSingleton(typeof(IValueSource<>), typeof(ValueSource<>)),
            o => o.ExposeHostService<IValueSource<int>>().ExposeHostService(typeof(IValueSource<>)));
        var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
        pluginHost.Load(pluginSandbox["Greeter"]);

        var services = pluginHost.GetPluginServices("Greeter");

        Assert.Same(closed, services.GetRequiredService<IValueSource<int>>());
        Assert.Equal(["closed", "open generic"], services.GetServices<IValueSource<int>>().Select(s => s.Name).Order());
    }

    /// <summary>
    /// An open generic whose constraints do not fit is skipped like Microsoft DI skips it, so the
    /// closed registration next to it is still forwarded.
    /// </summary>
    [Fact]
    public void Closed_registration_is_forwarded_next_to_an_unfitting_open_generic()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        var closed = new ValueSource<int> { Name = "closed" };
        using var serviceProvider = TestHost.CreateProvider(
            s => s.AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello"))
                .AddSingleton<IValueSource<int>>(_ => closed)
                .AddSingleton(typeof(IValueSource<>), typeof(ClassValueSource<>)),
            o => o.ExposeHostService<IValueSource<int>>().ExposeHostService(typeof(IValueSource<>)));
        var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
        pluginHost.Load(pluginSandbox["Greeter"]);

        Assert.Same(closed, pluginHost.GetPluginServices("Greeter").GetRequiredService<IValueSource<int>>());
    }

    /// <summary>A host singleton with a transient of the same service type next to it is created once, not on every load.</summary>
    [Fact]
    public void Host_singleton_next_to_a_transient_is_created_once()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var serviceProvider = TestHost.CreateProvider(
            s => s.AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello"))
                .AddSingleton<IValueSource<long>, CountingValueSource>()
                .AddTransient<IValueSource<long>, CountingValueSource>(),
            o => o.ExposeHostService<IValueSource<long>>());
        var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
        var created = CountingValueSource.Created;

        for (var i = 0; i < 3; i++)
        {
            pluginHost.Load(pluginSandbox["Greeter"]);
            pluginHost.Unload("Greeter");
        }

        Assert.Equal(created, CountingValueSource.Created);
    }

    /// <summary>
    /// A forwarded transient that only implements IAsyncDisposable, with such a dependency, is disposed
    /// once, together with its dependency, when the plug-in's scope is disposed asynchronously.
    /// </summary>
    [Fact]
    public async Task Forwarded_async_only_transients_are_disposed_once()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var serviceProvider = TestHost.CreateProvider(s => s
            .AddTransient<IGreetingPhrase, AsyncOnlyPhrase>()
            .AddTransient<AsyncOnlyResource>());
        var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
        pluginHost.Load(pluginSandbox["Greeter"]);
        var (phrases, resources) = (AsyncOnlyPhrase.Disposed, AsyncOnlyResource.Disposed);

        await using (var asyncServiceScope = pluginHost.GetPluginServices("Greeter").CreateAsyncScope())
        {
            Assert.Equal("Hey", asyncServiceScope.ServiceProvider.GetRequiredService<IGreetingPhrase>().Phrase);
        }

        Assert.Equal(phrases + 1, AsyncOnlyPhrase.Disposed);
        Assert.Equal(resources + 1, AsyncOnlyResource.Disposed);
    }

    /// <summary>Asking the host for all implementations again and again does not pile up forwarded transients.</summary>
    [Fact]
    public void Repeated_GetServices_does_not_keep_forwarded_transients()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");
        using var serviceProvider = TestHost.CreateProvider(s => s
            .AddSingleton<IGreetingPhrase>(new GreetingPhrase("Hello"))
            .AddTransient<DisposablePhrase>()
            .AddTransient<ICommand, TrackedCommand>());
        var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
        pluginHost.LoadAll(pluginSandbox.Root);

        Assert.Equal(1, CountCommands(pluginHost, times: 100));

        Assert.NotEmpty(TrackedCommand.Dependencies);
        Assert.True(TestHost.CollectUntil(() => TrackedCommand.Dependencies.All(w => !w.IsAlive)), "Forwarded transients are kept.");
    }

    /// <summary>
    /// Exposed host singletons are created before the plug-in host, so the container disposes them
    /// after the host has stopped the plug-ins.
    /// </summary>
    [Fact]
    public void Host_singletons_outlive_the_plugins_when_the_container_is_disposed()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        OrderedPhrase.Events.Clear();
        var serviceProvider = TestHost.CreateProvider(s => s.AddSingleton<IGreetingPhrase, OrderedPhrase>());
        var pluginHost = serviceProvider.GetRequiredService<PluginHost>();
        pluginHost.PluginUnloaded += (_, e) => OrderedPhrase.Events.Add("unloaded " + e.Plugin.Key);
        pluginHost.Load(pluginSandbox["Greeter"]);

        serviceProvider.Dispose();

        Assert.Equal(["unloaded Greeter", "phrase disposed"], OrderedPhrase.Events);
    }

    /// <summary>AddSplicer registers the host even if someone else registered SplicerOptions first.</summary>
    [Fact]
    public void AddSplicer_registers_the_host_next_to_foreign_options()
    {
        var serviceCollection = new ServiceCollection();
        serviceCollection.AddSingleton(new SplicerOptions());

        serviceCollection.AddSplicer();

        Assert.Single(serviceCollection, d => d.ServiceType == typeof(PluginHost));
    }

    /// <summary>The host cannot watch an extension point built on a plug-in type, such as a list of it.</summary>
    [Fact]
    public void Host_cannot_watch_extension_points_with_plugin_type_arguments()
    {
        using var pluginSandbox = new PluginSandbox("Greeter");
        using var pluginHost = TestHost.Create();
        pluginHost.Load(pluginSandbox["Greeter"]);

        var ex = Assert.Throws<TargetInvocationException>(() => WatchGreeterLists(pluginHost));
        Assert.IsType<ArgumentException>(ex.InnerException);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int CountCommands(PluginHost pluginHost, int times)
    {
        var count = 0;
        for (var i = 0; i < times; i++)
        {
            count = pluginHost.GetServices<ICommand>().Count;
        }

        return count;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void WatchGreeterLists(PluginHost pluginHost)
    {
        var greeterType = pluginHost.GetPluginServices("Greeter").GetRequiredService<PluginInfo>().Assembly!
            .GetTypes().Single(t => t.Name == "GreeterService").GetInterfaces().Single(i => i.Name == "IGreeter");
        var listType = typeof(List<>).MakeGenericType(greeterType);
        typeof(PluginHost).GetMethod(nameof(PluginHost.GetExtensions))!.MakeGenericMethod(listType).Invoke(pluginHost, null);
    }
}
