namespace EByte.Splicer;

/// <summary>
/// An exception thrown while a plug-in was loaded or unloaded, copied into plain strings. The exception object itself is
/// not kept: its stack trace references the plug-in's code and would keep the plug-in in memory.
/// </summary>
/// <param name="PluginKey">
/// The plug-in being loaded or unloaded when the error happened. The failing code is either the
/// plug-in's own or a host or extension handler that ran for it.
/// </param>
/// <param name="ExceptionType">The full name of the exception type.</param>
/// <param name="Message">The exception message.</param>
/// <param name="Details">The full exception text, including inner exceptions and stack traces.</param>
public sealed record PluginError(string PluginKey, string ExceptionType, string Message, string Details)
{
    /// <summary>Copies an exception.</summary>
    /// <param name="pluginKey">The plug-in being loaded or unloaded.</param>
    /// <param name="exception">The exception.</param>
    /// <returns>The detached copy.</returns>
    internal static PluginError From(string pluginKey, Exception exception)
    {
        return new(
            pluginKey,
            exception.GetType().FullName ?? exception.GetType().Name,
            Describe(exception, e => e.Message),
            Describe(exception, e => e.ToString()));
    }

    /// <summary>
    /// Reads text from an exception that plug-in code threw. Its overridden <c>Message</c> or
    /// <c>ToString</c> can throw too; that must not stop the plug-in from being unloaded.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <param name="read">Reads the text.</param>
    /// <returns>The text, or a replacement if reading it failed.</returns>
    internal static string Describe(Exception exception, Func<Exception, string> read)
    {
        try
        {
            return read(exception);
        }
        catch (Exception)
        {
            return $"{exception.GetType().FullName} (its message could not be read)";
        }
    }

    /// <summary>Returns the plug-in key and the full exception text.</summary>
    /// <returns>A description of the error.</returns>
    public override string ToString()
    {
        return $"{PluginKey}: {Details}";
    }
}
