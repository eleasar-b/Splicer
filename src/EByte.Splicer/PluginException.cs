namespace EByte.Splicer;

/// <summary>Thrown when a plug-in cannot be inspected, loaded or unloaded.</summary>
/// <remarks>
/// When the exception comes from plug-in code, it carries no inner exception: an exception thrown by
/// plug-in code would keep the plug-in in memory. The message contains the original exception text.
/// </remarks>
public sealed class PluginException : Exception
{
    /// <summary>Initializes a new instance with a message.</summary>
    /// <param name="message">The error message.</param>
    public PluginException(string message)
        : base(message)
    {
    }

    /// <summary>Initializes a new instance with a message and the exception that caused it.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="innerException">The exception that caused this one.</param>
    public PluginException(string message, Exception? innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Initializes an instance for a load plan that was carried out only in part.</summary>
    /// <param name="message">The error message.</param>
    /// <param name="loaded">The plug-ins that were loaded anyway.</param>
    /// <param name="unloadResult">The old generation that <see cref="PluginHost.Reload"/> unloaded, if any.</param>
    internal PluginException(string message, IReadOnlyList<PluginDescriptor> loaded, UnloadResult? unloadResult)
        : base(message)
    {
        Loaded = loaded;
        Unloaded = unloadResult;
    }

    /// <summary>
    /// Gets the plug-ins that were loaded anyway when <see cref="PluginHost.LoadAll(string)"/> or
    /// <see cref="PluginHost.Reload"/> failed for some plug-ins. Only the failed plug-ins and the
    /// plug-ins that depend on them were skipped.
    /// </summary>
    public IReadOnlyList<PluginDescriptor> Loaded { get; } = [];

    /// <summary>
    /// Gets the old generation that <see cref="PluginHost.Reload"/> had already unloaded when the new
    /// one failed to start, or null. Use it to check that the old generation is gone.
    /// </summary>
    public UnloadResult? Unloaded { get; }
}
