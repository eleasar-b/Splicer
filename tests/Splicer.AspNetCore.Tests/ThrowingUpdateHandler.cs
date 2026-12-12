using System.Reflection.Metadata;
using Splicer.AspNetCore.Tests;

[assembly: MetadataUpdateHandler(typeof(ThrowingUpdateHandler))]

namespace Splicer.AspNetCore.Tests;

/// <summary>A third-party hot reload handler that fails while <see cref="Throw"/> is set.</summary>
internal static class ThrowingUpdateHandler
{
    private static int s_calls;

    /// <summary>Gets or sets a value indicating whether <see cref="ClearCache"/> throws.</summary>
    public static bool Throw { get; set; }

    /// <summary>Gets how often <see cref="ClearCache"/> was called.</summary>
    public static int Calls => s_calls;

    /// <summary>Called by the runtime, and by Splicer on unload, to clear caches.</summary>
    /// <param name="types">The updated types, or null for all.</param>
    public static void ClearCache(Type[]? types)
    {
        Interlocked.Increment(ref s_calls);
        if (Throw)
        {
            throw new InvalidOperationException("Handler failed.");
        }
    }
}
