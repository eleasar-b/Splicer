using System.Reflection;
using System.Runtime.Loader;

namespace EByte.Splicer.Loading;

/// <summary>
/// Collectible load context for exactly one plug-in.
/// Resolution order for an assembly:
///  1. Shared host assemblies (e.g. EByte.Splicer.Abstractions) come from the default context.
///  2. Assemblies exported by dependencies come from their load context (same type identity).
///  3. Everything else is loaded privately from the plug-in's own folder.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _assemblyDependencyResolver;
    private readonly IReadOnlySet<string> _shared;
    private readonly IReadOnlyList<PluginLoadContext> _dependencies;

    /// <summary>Initializes a new collectible load context for a plug-in.</summary>
    /// <param name="pluginDescriptor">The plug-in.</param>
    /// <param name="sharedAssemblies">Assembly names that always come from the default context.</param>
    /// <param name="dependencies">The load contexts of the plug-ins this plug-in depends on.</param>
    public PluginLoadContext(
        PluginDescriptor pluginDescriptor,
        IReadOnlySet<string> sharedAssemblies,
        IReadOnlyList<PluginLoadContext> dependencies)
        : base(name: $"Splicer:{pluginDescriptor.Key}", isCollectible: true)
    {
        Descriptor = pluginDescriptor;
        _shared = sharedAssemblies;
        _dependencies = dependencies;
        _assemblyDependencyResolver = new AssemblyDependencyResolver(pluginDescriptor.ResolverAssemblyPath);
    }

    /// <summary>Gets the plug-in this context belongs to.</summary>
    public PluginDescriptor Descriptor { get; }

    /// <summary>Searches the dependencies recursively for a plug-in that exports the assembly.</summary>
    private PluginLoadContext? FindExporter(string assemblyName)
    {
        foreach (var depPluginLoadContext in _dependencies)
        {
            if (depPluginLoadContext.Descriptor.ExportsAssembly(assemblyName))
            {
                return depPluginLoadContext;
            }

            if (depPluginLoadContext.FindExporter(assemblyName) is { } transitivePluginLoadContext)
            {
                return transitivePluginLoadContext;
            }
        }

        return null;
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name!;

        if (_shared.Contains(name))
        {
            return null; // default context
        }

        if (FindExporter(name) is { } exporterPluginLoadContext)
        {
            return exporterPluginLoadContext.LoadFromAssemblyName(assemblyName);
        }

        if (_assemblyDependencyResolver.ResolveAssemblyToPath(assemblyName) is { } path)
        {
            return LoadWithoutLocking(path);
        }

        return null; // framework assemblies etc. come from the default context
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        return _assemblyDependencyResolver.ResolveUnmanagedDllToPath(unmanagedDllName) is { } path
            ? LoadUnmanagedDllFromPath(path)
            : IntPtr.Zero;
    }

    /// <summary>Loads the plug-in's main assembly.</summary>
    public Assembly LoadMainAssembly()
    {
        return LoadWithoutLocking(Descriptor.AssemblyPath
            ?? throw new InvalidOperationException($"'{Descriptor.Key}' is a contract package without a main assembly."));
    }

    /// <summary>
    /// Loads from a stream instead of a path so the DLL file is not locked and a plug-in can
    /// later be replaced while the host is running.
    /// </summary>
    private Assembly LoadWithoutLocking(string path)
    {
        using var dllMemoryStream = new MemoryStream(File.ReadAllBytes(path));
        var pdbPath = Path.ChangeExtension(path, ".pdb");
        if (!File.Exists(pdbPath))
        {
            return LoadFromStream(dllMemoryStream);
        }

        using var pdbMemoryStream = new MemoryStream(File.ReadAllBytes(pdbPath));
        return LoadFromStream(dllMemoryStream, pdbMemoryStream);
    }
}
