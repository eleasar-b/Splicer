namespace Splicer;

public sealed class PluginException(string message, Exception? inner = null) : Exception(message, inner);
