using EByte.Splicer.Samples.Greeter.Contracts;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.Extensions.Logging;

namespace EByte.Splicer.Samples.Greeter;

/// <summary>
/// Injects a host service and a host logger, and is disposed together with the plug-in's container.
/// </summary>
/// <param name="greetingPhrase">The greeting phrase provided by the host.</param>
/// <param name="logger">A logger created through the host's logging setup.</param>
internal sealed partial class GreeterService(IGreetingPhrase greetingPhrase, ILogger<GreeterService> logger) : IGreeter, IDisposable
{
    /// <inheritdoc />
    public string Greet(string name)
    {
        LogGreeting(logger, name);
        return $"{greetingPhrase.Phrase}, {name}!";
    }

    /// <inheritdoc />
    public void Dispose()
    {
        HostEvents.ReportDisposed();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Greeting {Name}")]
    private static partial void LogGreeting(ILogger logger, string name);
}
