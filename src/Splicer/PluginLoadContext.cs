using System.Reflection;
using System.Runtime.Loader;

namespace Splicer;

/// <summary>
/// Entladbarer Ladekontext für genau ein Plug-in.
/// Auflösungsreihenfolge für eine Assembly:
///  1. Geteilte Host-Assemblies (z. B. Splicer.Abstractions) kommen aus dem Default-Kontext.
///  2. Von Abhängigkeiten exportierte Assemblies kommen aus deren Ladekontext (gleiche Typ-Identität).
///  3. Alles andere wird privat aus dem eigenen Plug-in-Ordner geladen.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;
    private readonly IReadOnlySet<string> _shared;
    private readonly IReadOnlyList<PluginLoadContext> _dependencies;

    public PluginManifest Manifest { get; }

    public PluginLoadContext(
        PluginManifest manifest,
        IReadOnlySet<string> sharedAssemblies,
        IReadOnlyList<PluginLoadContext> dependencies)
        : base(name: $"Splicer:{manifest.Id}", isCollectible: true)
    {
        Manifest = manifest;
        _shared = sharedAssemblies;
        _dependencies = dependencies;
        _resolver = new AssemblyDependencyResolver(Path.Combine(manifest.Directory, manifest.Assembly));
    }

    /// <summary>Sucht rekursiv in den Abhängigkeiten nach einem Plug-in, das die Assembly exportiert.</summary>
    private PluginLoadContext? FindExporter(string assemblyName)
    {
        foreach (var dep in _dependencies)
        {
            if (dep.Manifest.Exports.Contains(assemblyName, StringComparer.OrdinalIgnoreCase))
                return dep;
            if (dep.FindExporter(assemblyName) is { } transitive)
                return transitive;
        }
        return null;
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var name = assemblyName.Name!;

        if (_shared.Contains(name))
            return null; // Default-Kontext

        if (FindExporter(name) is { } exporter)
            return exporter.LoadFromAssemblyName(assemblyName);

        if (_resolver.ResolveAssemblyToPath(assemblyName) is { } path)
            return LoadWithoutLocking(path);

        return null; // Framework-Assemblies usw. aus dem Default-Kontext
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
        => _resolver.ResolveUnmanagedDllToPath(unmanagedDllName) is { } path
            ? LoadUnmanagedDllFromPath(path)
            : IntPtr.Zero;

    /// <summary>Lädt die Haupt-Assembly des Plug-ins.</summary>
    public Assembly LoadMainAssembly()
        => LoadWithoutLocking(Path.Combine(Manifest.Directory, Manifest.Assembly));

    /// <summary>
    /// Lädt per Stream statt per Pfad, damit die DLL-Datei nicht gesperrt wird und ein Plug-in
    /// später im laufenden Betrieb ersetzt werden kann.
    /// </summary>
    private Assembly LoadWithoutLocking(string path)
    {
        using var dll = new MemoryStream(File.ReadAllBytes(path));
        var pdbPath = Path.ChangeExtension(path, ".pdb");
        if (!File.Exists(pdbPath))
            return LoadFromStream(dll);
        using var pdb = new MemoryStream(File.ReadAllBytes(pdbPath));
        return LoadFromStream(dll, pdb);
    }
}
