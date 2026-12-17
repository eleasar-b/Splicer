using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using EByte.Splicer.Metadata;
using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests;

/// <summary>
/// Tests for <see cref="PluginDescriptor.ImplementedInterfaces"/>, <see cref="PluginDescriptor.ServiceDependencies"/>
/// and <see cref="PluginDescriptor.ContractTypes"/>, read without loading the plug-in.
/// </summary>
[Collection(SerialTests.Name)]
public sealed class ServiceTypeTests
{
    /// <summary>A plug-in's interfaces, constructor services and contract interfaces are read from its folder.</summary>
    [Fact]
    public void Inspect_reads_provided_and_needed_services()
    {
        using var pluginSandbox = new PluginSandbox("Greeter", "Shouter");

        var greeterDescriptor = PluginHost.Inspect(pluginSandbox["Greeter"]);
        var shouterDescriptor = PluginHost.Inspect(pluginSandbox["Shouter"]);

        var greeterType = new TypeIdentity("Greeter.Contracts", "EByte.Splicer.Samples.Greeter.Contracts.IGreeter");
        Assert.Contains(greeterType, greeterDescriptor.ImplementedInterfaces);
        Assert.Contains(new TypeIdentity("EByte.Splicer.Abstractions", "EByte.Splicer.IPlugin"), greeterDescriptor.ImplementedInterfaces);
        Assert.Contains(new ServiceDependency(Identity<IGreetingPhrase>(), ServiceDependencyKind.Required), greeterDescriptor.ServiceDependencies);
        Assert.Equal(greeterType, Assert.Single(greeterDescriptor.ContractTypes).Type);

        Assert.Contains(Identity<ICommand>(), shouterDescriptor.ImplementedInterfaces);
        Assert.Contains(new ServiceDependency(greeterType, ServiceDependencyKind.Required), shouterDescriptor.ServiceDependencies);
        Assert.Empty(shouterDescriptor.ContractTypes);
        Assert.False(TestHost.IsAssemblyLoaded("Greeter"));
        Assert.False(TestHost.IsAssemblyLoaded("Shouter"));
    }

    /// <summary>Nullable and defaulted parameters are optional, enumerables are "many", base classes count.</summary>
    [Fact]
    public void Scan_tells_required_optional_and_many_apart()
    {
        var (interfaces, dependencies) = Scan();

        Assert.Contains(Identity<IPipeline>(), interfaces);
        // By full name: framework types are referenced through reference assemblies, not where they live
        var kinds = dependencies.ToDictionary(d => d.Type.FullName, d => d.Kind);
        Assert.Equal(ServiceDependencyKind.Required, kinds[typeof(IGreetingPhrase).FullName!]);
        Assert.Equal(ServiceDependencyKind.Optional, kinds[typeof(IPipeline).FullName!]);
        Assert.Equal(ServiceDependencyKind.Many, kinds[typeof(ICommand).FullName!]);
        Assert.Equal(ServiceDependencyKind.Optional, kinds[typeof(System.Text.StringBuilder).FullName!]);
        Assert.Equal(ServiceDependencyKind.Optional, kinds[typeof(HttpClient).FullName!]);
        Assert.Equal(ServiceDependencyKind.Optional, kinds[typeof(Uri).FullName!]);
        Assert.DoesNotContain(dependencies, d => d.Type.AssemblyName == "EByte.Splicer.Tests");
    }

    /// <summary>Only public constructors count, a service one of them leaves out is optional, and nested classes are read.</summary>
    [Fact]
    public void Scan_reads_only_public_constructors_and_nested_classes()
    {
        var kinds = Scan().Dependencies.ToDictionary(d => d.Type.FullName, d => d.Kind);

        // Required in one public constructor, left out by the other
        Assert.Equal(ServiceDependencyKind.Optional, kinds[typeof(MemoryStream).FullName!]);
        Assert.False(kinds.ContainsKey(typeof(Version).FullName!));
        Assert.Equal(ServiceDependencyKind.Optional, kinds[typeof(System.Text.RegularExpressions.Regex).FullName!]);
    }

    private static (IReadOnlyList<TypeIdentity> Interfaces, IReadOnlyList<ServiceDependency> Dependencies) Scan()
    {
        using var fileStream = File.OpenRead(typeof(ServiceTypeTests).Assembly.Location);
        using var peReader = new PEReader(fileStream);
        return ServiceTypeScanner.Scan(peReader.GetMetadataReader());
    }

    private static TypeIdentity Identity<T>()
    {
        return new TypeIdentity(typeof(T).Assembly.GetName().Name!, typeof(T).FullName!);
    }
}
