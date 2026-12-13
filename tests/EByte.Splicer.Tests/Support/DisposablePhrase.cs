using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests.Support;

/// <summary>A transient, disposable host service that remembers its last instance weakly.</summary>
internal sealed class DisposablePhrase : IGreetingPhrase, IDisposable
{
    /// <summary>Initializes a new instance.</summary>
    public DisposablePhrase()
    {
        LastCreated = new WeakReference(this);
    }

    /// <summary>Gets a weak reference to the most recently created instance.</summary>
    public static WeakReference? LastCreated { get; private set; }

    /// <inheritdoc />
    public string Phrase => "Howdy";

    /// <inheritdoc />
    public void Dispose()
    {
    }
}
