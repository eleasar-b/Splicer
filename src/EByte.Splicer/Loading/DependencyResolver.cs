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
    private static readonly Lazy<Dictionary<string, string>> _trustedPlatformAssemblies = new(() =>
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
    /// <param name="rejected">
    /// Plug-ins a filter left out; a candidate that needs one of them fails with a message that says so.
    /// </param>
    /// <returns>The candidates in an order that loads dependencies first.</returns>
    /// <exception cref="PluginException">
    /// Duplicate or already loaded keys or ids, conflicting contracts, missing, incompatible or circular dependencies.
    /// </exception>
    public IReadOnlyList<PlannedLoad> Plan(
        IEnumerable<PluginDescriptor> loaded,
        IReadOnlyList<PluginDescriptor> candidates,
        IDictionary<string, string>? failures = null,
        IReadOnlyList<PluginDescriptor>? rejected = null)
    {
        var loadedList = loaded.ToList();
        CheckIdentities(loadedList, candidates);
        loaded = loadedList;

        var exporters = new Dictionary<string, PluginDescriptor>(StringComparer.OrdinalIgnoreCase);
        foreach (var pluginDescriptor in loaded.Concat(candidates))
        {
            AddExports(exporters, pluginDescriptor);
        }

        var dependencies = new Dictionary<string, List<string>>(PluginKeyFormat.Comparer);
        foreach (var candidatePluginDescriptor in candidates)
        {
            try
            {
                dependencies[candidatePluginDescriptor.Key] = FindDependencies(candidatePluginDescriptor, exporters, rejected ?? []);
            }
            catch (PluginException ex) when (failures is not null)
            {
                failures[candidatePluginDescriptor.Key] = ex.Message;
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

        foreach (var candidatePluginDescriptor in candidates)
        {
            if (loaded.FirstOrDefault(l => PluginKeyFormat.Comparer.Equals(l.Key, candidatePluginDescriptor.Key)) is { } sameKeyLoadedPluginDescriptor)
            {
                throw new PluginException(
                    $"The plug-in '{candidatePluginDescriptor.Key}' in '{candidatePluginDescriptor.Directory}' cannot be loaded: a plug-in with this key is already loaded from '{sameKeyLoadedPluginDescriptor.Directory}'.");
            }

            if (candidatePluginDescriptor.Id != Guid.Empty && loaded.FirstOrDefault(l => l.Id == candidatePluginDescriptor.Id) is { } sameIdLoadedPluginDescriptor)
            {
                throw new PluginException(
                    $"The plug-in '{candidatePluginDescriptor.Key}' in '{candidatePluginDescriptor.Directory}' cannot be loaded: its id {candidatePluginDescriptor.Id} is already used by " +
                    $"'{sameIdLoadedPluginDescriptor.Key}' from '{sameIdLoadedPluginDescriptor.Directory}'.");
            }
        }
    }

    private static void AddExports(Dictionary<string, PluginDescriptor> exporters, PluginDescriptor pluginDescriptor)
    {
        foreach (var contractAssemblyIdentity in pluginDescriptor.Exports)
        {
            if (exporters.TryGetValue(contractAssemblyIdentity.Name, out var otherPluginDescriptor) && !PluginKeyFormat.Comparer.Equals(otherPluginDescriptor.Key, pluginDescriptor.Key))
            {
                throw new PluginException(
                    $"Both '{otherPluginDescriptor.Key}' and '{pluginDescriptor.Key}' ship the contract assembly '{contractAssemblyIdentity.Name}'. " +
                    "Only one plug-in may ship it; consumers reference it with Private=\"false\". " +
                    "If several plug-ins implement it, move it into its own contract package.");
            }

            exporters[contractAssemblyIdentity.Name] = pluginDescriptor;
        }
    }

    /// <summary>
    /// The plug-ins whose contracts <paramref name="pluginDescriptor"/> references, after checking that the
    /// provided contract versions are compatible. A referenced assembly that no plug-in exports must
    /// be resolvable by the host, otherwise loading would fail later.
    /// </summary>
    private List<string> FindDependencies(PluginDescriptor pluginDescriptor, Dictionary<string, PluginDescriptor> exporters, IReadOnlyList<PluginDescriptor> rejected)
    {
        var dependencies = new List<string>();
        foreach (var referenceAssemblyIdentity in pluginDescriptor.References)
        {
            if (exporters.TryGetValue(referenceAssemblyIdentity.Name, out var exporterPluginDescriptor))
            {
                if (PluginKeyFormat.Comparer.Equals(exporterPluginDescriptor.Key, pluginDescriptor.Key))
                {
                    continue;
                }

                CheckVersion(pluginDescriptor, referenceAssemblyIdentity, exporterPluginDescriptor);
                if (!dependencies.Contains(exporterPluginDescriptor.Key, PluginKeyFormat.Comparer))
                {
                    dependencies.Add(exporterPluginDescriptor.Key);
                }
            }
            else if (rejected.FirstOrDefault(r => r.ExportsAssembly(referenceAssemblyIdentity.Name)) is { } rejectedPluginDescriptor)
            {
                throw new PluginException(
                    $"Plug-in '{pluginDescriptor.Key}' references '{referenceAssemblyIdentity}' from '{rejectedPluginDescriptor.Key}', " +
                    "which the filter of this LoadAll call rejected and which is not loaded yet. Accept it in the filter or load it first.");
            }
            else if (!TryGetHostVersion(referenceAssemblyIdentity.Name, out var hostVersion))
            {
                throw new PluginException(
                    $"Plug-in '{pluginDescriptor.Key}' references '{referenceAssemblyIdentity}', but neither a loaded plug-in nor the host provides it.");
            }
            else if (hostVersion is not null && hostVersion < referenceAssemblyIdentity.Version)
            {
                throw new PluginException(
                    $"Plug-in '{pluginDescriptor.Key}' was built against {referenceAssemblyIdentity}, but the host provides version {hostVersion}. " +
                    "Update the host or build the plug-in against the host's version.");
            }
        }

        return dependencies;
    }

    private static void CheckVersion(PluginDescriptor pluginDescriptor, AssemblyIdentity referenceAssemblyIdentity, PluginDescriptor exporterPluginDescriptor)
    {
        var providedAssemblyIdentity = exporterPluginDescriptor.Exports.First(e => string.Equals(e.Name, referenceAssemblyIdentity.Name, StringComparison.OrdinalIgnoreCase));
        if (!ContractVersionPolicy.IsCompatible(providedAssemblyIdentity.Version, referenceAssemblyIdentity.Version))
        {
            throw new PluginException(
                $"Plug-in '{pluginDescriptor.Key}' was built against {referenceAssemblyIdentity}, but '{exporterPluginDescriptor.Key}' provides {providedAssemblyIdentity}. " +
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
        var loadedAssembly = AssemblyLoadContext.Default.Assemblies
            .FirstOrDefault(a => string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase));
        if (loadedAssembly is not null)
        {
            version = loadedAssembly.GetName().Version;
            return true;
        }

        if (_trustedPlatformAssemblies.Value.TryGetValue(name, out var path))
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

        void Visit(PluginDescriptor pluginDescriptor)
        {
            if (finished.TryGetValue(pluginDescriptor.Key, out var done))
            {
                if (!done)
                {
                    throw new PluginException($"Circular dependency at '{pluginDescriptor.Key}'.");
                }

                return;
            }

            finished[pluginDescriptor.Key] = false;
            foreach (var dependencyId in dependencies[pluginDescriptor.Key])
            {
                if (byKey.TryGetValue(dependencyId, out var dependencyPluginDescriptor))
                {
                    Visit(dependencyPluginDescriptor); // otherwise it is already loaded
                }
            }

            finished[pluginDescriptor.Key] = true;
            order.Add(new PlannedLoad(pluginDescriptor, dependencies[pluginDescriptor.Key]));
        }

        foreach (var candidatePluginDescriptor in candidates)
        {
            Visit(candidatePluginDescriptor);
        }

        return order;
    }
}
