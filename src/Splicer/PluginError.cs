namespace Splicer;

/// <summary>
/// An exception that plug-in code threw, copied into plain strings. The exception object itself is
/// not kept: its stack trace references the plug-in's code and would keep the plug-in in memory.
/// </summary>
/// <param name="PluginId">The plug-in whose code failed.</param>
/// <param name="ExceptionType">The full name of the exception type.</param>
/// <param name="Message">The exception message.</param>
/// <param name="Details">The full exception text, including inner exceptions and stack traces.</param>
public sealed record PluginError(string PluginId, string ExceptionType, string Message, string Details)
{
    /// <summary>Copies an exception.</summary>
    /// <param name="pluginId">The plug-in whose code failed.</param>
    /// <param name="exception">The exception.</param>
    /// <returns>The detached copy.</returns>
    internal static PluginError From(string pluginId, Exception exception)
        => new(pluginId, exception.GetType().FullName ?? exception.GetType().Name, exception.Message, exception.ToString());

    /// <summary>Returns the plug-in id and the full exception text.</summary>
    /// <returns>A description of the error.</returns>
    public override string ToString() => $"{PluginId}: {Details}";
}
