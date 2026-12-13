namespace EByte.Splicer;

/// <summary>Result of <see cref="PluginHost.Reload"/>.</summary>
/// <param name="Unloaded">
/// The old generation. Use <see cref="UnloadResult.WaitForCollection"/> to check that it is gone.
/// </param>
/// <param name="Loaded">The newly loaded plug-ins in load order.</param>
public sealed record ReloadResult(UnloadResult Unloaded, IReadOnlyList<PluginDescriptor> Loaded);
