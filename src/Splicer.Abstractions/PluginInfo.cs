namespace Splicer;

/// <summary>Information about the current plug-in. Can be injected into the plug-in's own services.</summary>
/// <param name="Id">The plug-in's id.</param>
/// <param name="Directory">Full path of the plug-in's folder.</param>
public sealed record PluginInfo(string Id, string Directory);
