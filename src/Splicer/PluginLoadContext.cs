using System.Reflection;
using System.Runtime.Loader;

namespace Splicer;

/// <summary>
/// Collectible load context for exactly one plug-in.
/// Resolution order for an assembly:
///  1. Shared host assemblies (e.g. Splicer.Abstractions) come from the default context.
///  2. Assemblies exported by dependencies come from their load context (same type identity).
///  3. Everything else is loaded privately from the plug-in's own folder.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;
    private readonly IReadOnlySet<string> _shared;
    private readonly IReadOnlyList<PluginLoadContext> _dependencies;

    /// <summary>Initializes a new collectible load context for a plug-in.</summary>
    /// <param name="descriptor">The plug-in.</param>
    /// <param name="sharedAssemblies">Assembly names that always come from the default context.</param>
    /// <param name="dependencies">The load contexts of the plug-ins this plug-in depends on.</param>
    public PluginLoadContext(
        PluginDescriptor descriptor,
        IReadOnlySet<string> sharedAssemblies,
        IReadOnlyList<PluginLoadContext> dependencies)
        : base(name: $"Splicer:{descriptor.Id}", isCollectible: true)
    {
        Descriptor = descriptor;
        _shared = sharedAssemblies;
        _dependencies = dependencies;
        _resolver = new AssemblyDependencyResolver(
            descriptor.AssemblyPath ?? Path.Combine(descriptor.Directory, descriptor.Exports[0].Name + ".dll"));
    }

    /// <summary>Gets the plug-in this context belongs to.</summary>
    public PluginDescriptor Descriptor { get; }

    /// <summary>Searches the dependencies recursively for a plug-in that exports the assembly.</summary>
    private PluginLoadContext? FindExporter(string assemblyName)
    {
        foreach (var dep in _dependencies)
        {
            if (dep.Descriptor.ExportsAssembly(assemblyName))
            {
                return dep;
            }

            if (dep.FindExporter(assemblyName) is { } transitive)
            {
                return transitive;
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

        if (FindExporter(name) is { } exporter)
        {
            return exporter.LoadFromAssemblyName(assemblyName);
        }

        if (_resolver.ResolveAssemblyToPath(assemblyName) is { } path)
        {
            return LoadWithoutLocking(path);
        }

        return null; // framework assemblies etc. come from the default context
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        => _resolver.ResolveUnmanagedDllToPath(unmanagedDllName) is { } path
            ? LoadUnmanagedDllFromPath(path)
            : IntPtr.Zero;

    /// <summary>Loads the plug-in's main assembly.</summary>
    public Assembly LoadMainAssembly()
        => LoadWithoutLocking(Descriptor.AssemblyPath
            ?? throw new InvalidOperationException($"'{Descriptor.Id}' is a contract package without a main assembly."));

    /// <summary>
    /// Loads from a stream instead of a path so the DLL file is not locked and a plug-in can
    /// later be replaced while the host is running.
    /// </summary>
    private Assembly LoadWithoutLocking(string path)
    {
        using var dll = new MemoryStream(File.ReadAllBytes(path));
        var pdbPath = Path.ChangeExtension(path, ".pdb");
        if (!File.Exists(pdbPath))
        {
            return LoadFromStream(dll);
        }

        using var pdb = new MemoryStream(File.ReadAllBytes(pdbPath));
        return LoadFromStream(dll, pdb);
    }
}
