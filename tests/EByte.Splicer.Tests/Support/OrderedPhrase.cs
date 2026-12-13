using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests.Support;

/// <summary>A disposable host singleton that writes to <see cref="Events"/> when it is disposed.</summary>
internal sealed class OrderedPhrase : IGreetingPhrase, IDisposable
{
    /// <summary>Gets the shared event log of a test.</summary>
    public static List<string> Events { get; } = [];

    /// <inheritdoc />
    public string Phrase => "Hello";

    /// <inheritdoc />
    public void Dispose()
    {
        Events.Add("phrase disposed");
    }
}
