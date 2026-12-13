namespace EByte.Splicer.AspNetCore.Caches;

/// <summary>The type <see cref="JsonAccessorCacheEviction"/> serializes to trigger the eviction.</summary>
/// <param name="Value">Any value.</param>
internal sealed record EvictionProbe(int Value);
