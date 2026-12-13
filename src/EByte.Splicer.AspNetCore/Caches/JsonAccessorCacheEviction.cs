using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace EByte.Splicer.AspNetCore.Caches;

/// <summary>
/// Makes System.Text.Json drop the accessors it compiled for an unloaded plug-in's types.
/// </summary>
/// <remarks>
/// The reflection-based serializer keeps the constructors and property accessors it emits in a
/// process-wide cache. Entries that were not used for about a second are evicted, but only while the
/// serializer builds metadata for some type. Until that happens, the cache keeps an unloaded
/// plug-in's types, and with them the whole plug-in, in memory. This class builds metadata for a
/// small type of its own a little later, which runs the eviction. It only uses public API; if the
/// serializer changes its caching, this does no harm.
/// </remarks>
internal static class JsonAccessorCacheEviction
{
    private static readonly TimeSpan[] _delays = [TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(5)];

    /// <summary>Runs the eviction twice: shortly after the entries have expired, and once more later.</summary>
    public static void Schedule()
    {
        foreach (var delay in _delays)
        {
            _ = Task.Delay(delay).ContinueWith(static _ => BuildMetadata(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    /// <summary>
    /// Serializes with a new resolver instance, so the metadata is built again instead of being
    /// taken from a cache shared with equal options.
    /// </summary>
    // A new instance is the point here, not a mistake.
#pragma warning disable CA1869
    private static void BuildMetadata()
    {
        JsonSerializer.Serialize(new EvictionProbe(0), new JsonSerializerOptions { TypeInfoResolver = new DefaultJsonTypeInfoResolver() });
    }
#pragma warning restore CA1869
}
