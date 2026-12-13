using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests.Support;

/// <summary>The host's implementation of <see cref="IGreetingPhrase"/>.</summary>
/// <param name="phrase">The greeting.</param>
internal sealed class GreetingPhrase(string phrase) : IGreetingPhrase
{
    /// <inheritdoc />
    public string Phrase { get; } = phrase;
}
