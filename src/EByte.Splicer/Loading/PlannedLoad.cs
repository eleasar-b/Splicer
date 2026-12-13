namespace EByte.Splicer.Loading;

/// <summary>One step of a load plan: a plug-in and the keys of the plug-ins it depends on.</summary>
/// <param name="Plugin">The plug-in to load.</param>
/// <param name="DependencyKeys">Keys of the plug-ins whose contracts it references.</param>
internal sealed record PlannedLoad(PluginDescriptor Plugin, IReadOnlyList<string> DependencyKeys);
