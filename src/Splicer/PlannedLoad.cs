namespace Splicer;

/// <summary>One step of a load plan: a plug-in and the ids of the plug-ins it depends on.</summary>
/// <param name="Plugin">The plug-in to load.</param>
/// <param name="DependencyIds">Ids of the plug-ins whose contracts it references.</param>
internal sealed record PlannedLoad(PluginDescriptor Plugin, IReadOnlyList<string> DependencyIds);
