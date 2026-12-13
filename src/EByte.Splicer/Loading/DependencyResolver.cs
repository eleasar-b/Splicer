using System.Reflection;
using System.Runtime.Loader;
using EByte.Splicer.Metadata;

namespace EByte.Splicer.Loading;

/// <summary>
/// Works out which plug-ins depend on which, from the contracts they export and reference, and
/// in which order they have to be loaded.
/// </summary>
/// <param name="sharedAssemblies">Assembly names the host shares with all plug-ins.</param>
internal sealed class DependencyResolver(IReadOnlySet<string> sharedAssemblies)
{
    private static readonly Lazy<Dictionary<string, string>> s_trustedPlatformAssemblies = new(() =>
        ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .DistinctBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(p => Path.GetFileNameWithoutExtension(p), StringComparer.OrdinalIgnoreCase));

    /// <summary>Plans loading <paramref name="candidates"/> next to the already loaded plug-ins.</summary>
    /// <param name="loaded">The plug-ins that are already loaded.</param>
    /// <param name="candidates">The plug-ins to load.</param>
    /// <param name="failures">
    /// If given, a candidate with missing or incompatible dependencies is left out of the plan and its
    /// error is added here by key, instead of being thrown.
    /// </param>
    /// <returns>The candidates in an order that loads dependencies first.</returns>
    /// <exception cref="PluginException">
    /// Duplicate or already loaded keys or ids, conflicting contracts, missing, incompatible or circular dependencies.
    /// </exception>
    public IReadOnlyList<PlannedLoad> Plan(
        IEnumerable<PluginDescriptor> loaded,
        IReadOnlyList<PluginDescriptor> candidates,
        IDictionary<string, string>? failures = null)
    {
        var loadedList = loaded.ToList();
        CheckIdentities(loadedList, candidates);
        loaded = loadedList;

        var exporters = new Dictionary<string, PluginDescriptor>(StringComparer.OrdinalIgnoreCase);
        foreach (var plugin in loaded.Concat(candidates))
        {
            AddExports(exporters, plugin);
        }

        var dependencies = new Dictionary<string, List<string>>(PluginKeyFormat.Comparer);
        foreach (var candidate in candidates)
        {
            try
            {
                dependencies[candidate.Key] = FindDependencies(candidate, exporters);
            }
            catch (PluginException ex) when (failures is not null)
            {
                failures[candidate.Key] = ex.Message;
            }
        }

        return SortTopologically([.. candidates.Where(c => dependencies.ContainsKey(c.Key))], dependencies);
    }

    /// <summary>Rejects candidates whose key or id is used twice or by a loaded plug-in.</summary>
    private static void CheckIdentities(List<PluginDescriptor> loaded, IReadOnlyList<PluginDescriptor> candidates)
    {
        if (candidates.GroupBy(d => d.Key, PluginKeyFormat.Comparer).FirstOrDefault(g => g.Count() > 1) is { } sameKey)
        {
            throw new PluginException(
                $"Several folders contain a plug-in with the key '{sameKey.Key}': {string.Join(", ", sameKey.Select(d => d.Directory))}.");
        }

        if (candidates.Where(d => d.Id != Guid.Empty).GroupBy(d => d.Id).FirstOrDefault(g => g.Count() > 1) is { } sameId)
        {
            throw new PluginException(
                $"Several folders contain a plug-in with the id {sameId.Key}: {string.Join(", ", sameId.Select(d => d.Directory))}.");
        }

        foreach (var candidate in candidates)
        {
            if (loaded.FirstOrDefault(l => PluginKeyFormat.Comparer.Equals(l.Key, candidate.Key)) is { } sameKeyLoaded)
            {
                throw new PluginException(
                    $"The plug-in '{candidate.Key}' in '{candidate.Directory}' cannot be loaded: a plug-in with this key is already loaded from '{sameKeyLoaded.Directory}'.");
            }

            if (candidate.Id != Guid.Empty && loaded.FirstOrDefault(l => l.Id == candidate.Id) is { } sameIdLoaded)
            {
                throw new PluginException(
                    $"The plug-in '{candidate.Key}' in '{candidate.Directory}' cannot be loaded: its id {candidate.Id} is already used by " +
                    $"'{sameIdLoaded.Key}' from '{sameIdLoaded.Directory}'.");
            }
        }
    }

    private static void AddExports(Dictionary<string, PluginDescriptor> exporters, PluginDescriptor plugin)
    {
        foreach (var contract in plugin.Exports)
        {
            if (exporters.TryGetValue(contract.Name, out var other) && !PluginKeyFormat.Comparer.Equals(other.Key, plugin.Key))
            {
                throw new PluginException(
                    $"Both '{other.Key}' and '{plugin.Key}' ship the contract assembly '{contract.Name}'. " +
                    "Only one plug-in may ship it; consumers reference it with Private=\"false\". " +
                    "If several plug-ins implement it, move it into its own contract package.");
            }

            exporters[contract.Name] = plugin;
        }
    }

    /// <summary>
    /// The plug-ins whose contracts <paramref name="plugin"/> references, after checking that the
    /// provided contract versions are compatible. A referenced assembly that no plug-in exports must
    /// be resolvable by the host, otherwise loading would fail later.
    /// </summary>
    private List<string> FindDependencies(PluginDescriptor plugin, Dictionary<string, PluginDescriptor> exporters)
    {
        var dependencies = new List<string>();
        foreach (var reference in plugin.References)
        {
            if (exporters.TryGetValue(reference.Name, out var exporter))
            {
                if (PluginKeyFormat.Comparer.Equals(exporter.Key, plugin.Key))
                {
                    continue;
                }

                CheckVersion(plugin, reference, exporter);
                if (!dependencies.Contains(exporter.Key, PluginKeyFormat.Comparer))
                {
                    dependencies.Add(exporter.Key);
                }
            }
            else if (!TryGetHostVersion(reference.Name, out var hostVersion))
            {
                throw new PluginException(
                    $"Plug-in '{plugin.Key}' references '{reference}', but neither a loaded plug-in nor the host provides it.");
            }
            else if (hostVersion is not null && hostVersion < reference.Version)
            {
                throw new PluginException(
                    $"Plug-in '{plugin.Key}' was built against {reference}, but the host provides version {hostVersion}. " +
                    "Update the host or build the plug-in against the host's version.");
            }
        }

        return dependencies;
    }

    private static void CheckVersion(PluginDescriptor plugin, AssemblyIdentity reference, PluginDescriptor exporter)
    {
        var provided = exporter.Exports.First(e => string.Equals(e.Name, reference.Name, StringComparison.OrdinalIgnoreCase));
        if (!ContractVersionPolicy.IsCompatible(provided.Version, reference.Version))
        {
            throw new PluginException(
                $"Plug-in '{plugin.Key}' was built against {reference}, but '{exporter.Key}' provides {provided}. " +
                "The major versions must match and the provided version must not be lower.");
        }
    }

    /// <summary>
    /// Checks whether the default load context can provide an assembly (framework, host, shared) and
    /// in which version. The version is null if it cannot be determined yet.
    /// </summary>
    private bool TryGetHostVersion(string name, out Version? version)
    {
        version = null;
        var loaded = AssemblyLoadContext.Default.Assemblies
            .FirstOrDefault(a => string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase));
        if (loaded is not null)
        {
            version = loaded.GetName().Version;
            return true;
        }

        if (s_trustedPlatformAssemblies.Value.TryGetValue(name, out var path))
        {
            try
            {
                version = AssemblyName.GetAssemblyName(path).Version;
            }
            catch (Exception ex) when (ex is IOException or BadImageFormatException or UnauthorizedAccessException)
            {
                // Provided, version unknown.
            }

            return true;
        }

        // A shared assembly that is not loaded yet: the host may still load it.
        return sharedAssemblies.Contains(name);
    }

    private static List<PlannedLoad> SortTopologically(
        IReadOnlyList<PluginDescriptor> candidates,
        Dictionary<string, List<string>> dependencies)
    {
        var byKey = candidates.ToDictionary(c => c.Key, PluginKeyFormat.Comparer);
        var order = new List<PlannedLoad>();
        var finished = new Dictionary<string, bool>(PluginKeyFormat.Comparer); // false = visiting

        void Visit(PluginDescriptor plugin)
        {
            if (finished.TryGetValue(plugin.Key, out var done))
            {
                if (!done)
                {
                    throw new PluginException($"Circular dependency at '{plugin.Key}'.");
                }

                return;
            }

            finished[plugin.Key] = false;
            foreach (var dependencyId in dependencies[plugin.Key])
            {
                if (byKey.TryGetValue(dependencyId, out var dependency))
                {
                    Visit(dependency); // otherwise it is already loaded
                }
            }

            finished[plugin.Key] = true;
            order.Add(new PlannedLoad(plugin, dependencies[plugin.Key]));
        }

        foreach (var candidate in candidates)
        {
            Visit(candidate);
        }

        return order;
    }
}
