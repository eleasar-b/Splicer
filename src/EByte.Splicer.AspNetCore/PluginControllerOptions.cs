using EByte.Splicer.AspNetCore.Controllers;

namespace EByte.Splicer.AspNetCore;

/// <summary>Options for the controllers that plug-ins add to an ASP.NET Core application.</summary>
public sealed class PluginControllerOptions
{
    /// <summary>
    /// Gets or sets how long unloading a plug-in waits for its in-flight requests after its controllers
    /// were removed. When the time is up, the plug-in is unloaded anyway and a warning is logged; the
    /// requests that are still running keep the plug-in in memory until they end. Defaults to ten seconds.
    /// <see cref="Timeout.InfiniteTimeSpan"/> waits until they have ended.
    /// </summary>
    /// <remarks>
    /// Unloading runs under the plug-in host's lock, and plug-ins are drained one after the other:
    /// unloading a plug-in with dependents can take up to this time once per plug-in.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The value is negative and not <see cref="Timeout.InfiniteTimeSpan"/>.</exception>
    public TimeSpan DrainTimeout
    {
        get;
        set
        {
            if (value < TimeSpan.Zero && value != Timeout.InfiniteTimeSpan)
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The drain timeout must not be negative.");
            }

            field = value;
        }
    } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Gets or sets the prefix of all plug-in controller routes. <c>[plugin]</c> stands for the
    /// plug-in's key in lower case, so the routes of a plug-in with the key <c>EByte.Postgres</c> start
    /// with <c>api/ebyte.postgres/</c> by default. Routing ignores case, so <c>/api/EByte.Postgres/...</c>
    /// works as well; generated links use the lower-case form. Defaults to <c>api/[plugin]</c>.
    /// </summary>
    /// <exception cref="ArgumentException">The value does not contain <c>[plugin]</c>.</exception>
    public string RoutePrefix
    {
        get;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!value.Contains(PluginRoutePrefixConvention.Placeholder, StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    $"The route prefix must contain {PluginRoutePrefixConvention.Placeholder}, so that plug-ins cannot collide.", nameof(value));
            }

            field = value;
        }
    } = "api/[plugin]";
}
