namespace Splicer;

/// <summary>Thrown when a plug-in cannot be inspected, loaded or unloaded.</summary>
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
}
