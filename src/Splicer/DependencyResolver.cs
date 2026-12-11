using System.Runtime.Loader;

namespace Splicer;

/// <summary>
/// Works out which plug-ins depend on which, from the contracts they export and reference, and
/// in which order they have to be loaded.
/// </summary>
/// <param name="sharedAssemblies">Assembly names the host shares with all plug-ins.</param>
internal sealed class DependencyResolver(IReadOnlySet<string> sharedAssemblies)
{
    private static readonly Lazy<HashSet<string>> s_trustedPlatformAssemblies = new(() =>
        ((AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string) ?? "")
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(Path.GetFileNameWithoutExtension)
            .OfType<string>()
            .ToHashSet(StringComparer.OrdinalIgnoreCase));

    /// <summary>Plans loading <paramref name="candidates"/> next to the already loaded plug-ins.</summary>
    /// <param name="loaded">The plug-ins that are already loaded.</param>
    /// <param name="candidates">The plug-ins to load. Must not contain loaded plug-ins.</param>
    /// <returns>The candidates in an order that loads dependencies first.</returns>
    /// <exception cref="PluginException">Duplicate ids, conflicting contracts, missing or circular dependencies.</exception>
    public IReadOnlyList<PlannedLoad> Plan(IEnumerable<PluginDescriptor> loaded, IReadOnlyList<PluginDescriptor> candidates)
    {
        var duplicate = candidates.GroupBy(d => d.Id, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Count() > 1);
        if (duplicate is not null)
        {
            throw new PluginException($"Several folders contain the plug-in '{duplicate.Key}'.");
        }

        var exporters = new Dictionary<string, PluginDescriptor>(StringComparer.OrdinalIgnoreCase);
        foreach (var plugin in loaded.Concat(candidates))
        {
            AddExports(exporters, plugin);
        }

        var dependencies = candidates.ToDictionary(
            c => c.Id,
            c => FindDependencies(c, exporters),
            StringComparer.OrdinalIgnoreCase);

        return SortTopologically(candidates, dependencies);
    }

    private static void AddExports(Dictionary<string, PluginDescriptor> exporters, PluginDescriptor plugin)
    {
        foreach (var contract in plugin.Exports)
        {
            if (exporters.TryGetValue(contract.Name, out var other) && !string.Equals(other.Id, plugin.Id, StringComparison.OrdinalIgnoreCase))
            {
                throw new PluginException(
                    $"Both '{other.Id}' and '{plugin.Id}' ship the contract assembly '{contract.Name}'. " +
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
                if (string.Equals(exporter.Id, plugin.Id, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                CheckVersion(plugin, reference, exporter);
                if (!dependencies.Contains(exporter.Id, StringComparer.OrdinalIgnoreCase))
                {
                    dependencies.Add(exporter.Id);
                }
            }
            else if (!IsHostAssembly(reference.Name))
            {
                throw new PluginException(
                    $"Plug-in '{plugin.Id}' references '{reference}', but neither a loaded plug-in nor the host provides it.");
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
                $"Plug-in '{plugin.Id}' was built against {reference}, but '{exporter.Id}' provides {provided}. " +
                "The major versions must match and the provided version must not be lower.");
        }
    }

    /// <summary>True if the default load context can provide the assembly (framework, host, shared).</summary>
    private bool IsHostAssembly(string name)
        => sharedAssemblies.Contains(name)
           || s_trustedPlatformAssemblies.Value.Contains(name)
           || AssemblyLoadContext.Default.Assemblies.Any(a => string.Equals(a.GetName().Name, name, StringComparison.OrdinalIgnoreCase));

    private static List<PlannedLoad> SortTopologically(
        IReadOnlyList<PluginDescriptor> candidates,
        Dictionary<string, List<string>> dependencies)
    {
        var byId = candidates.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var order = new List<PlannedLoad>();
        var finished = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase); // false = visiting

        void Visit(PluginDescriptor plugin)
        {
            if (finished.TryGetValue(plugin.Id, out var done))
            {
                if (!done)
                {
                    throw new PluginException($"Circular dependency at '{plugin.Id}'.");
                }

                return;
            }

            finished[plugin.Id] = false;
            foreach (var dependencyId in dependencies[plugin.Id])
            {
                if (byId.TryGetValue(dependencyId, out var dependency))
                {
                    Visit(dependency); // otherwise it is already loaded
                }
            }

            finished[plugin.Id] = true;
            order.Add(new PlannedLoad(plugin, dependencies[plugin.Id]));
        }

        foreach (var candidate in candidates)
        {
            Visit(candidate);
        }

        return order;
    }
}
