namespace Splicer;

/// <summary>Information about the current plug-in. Can be injected into the plug-in's own services.</summary>
public sealed record PluginInfo(string Id, string Directory);
