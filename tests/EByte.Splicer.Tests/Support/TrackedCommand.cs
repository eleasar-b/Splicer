using System.Collections.Concurrent;
using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests.Support;

/// <summary>A transient host command with a disposable dependency, which it remembers weakly.</summary>
internal sealed class TrackedCommand : ICommand
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="dependencyDisposablePhrase">A disposable transient; the scope that created it keeps it until disposed.</param>
    public TrackedCommand(DisposablePhrase dependencyDisposablePhrase)
    {
        Dependencies.Add(new WeakReference(dependencyDisposablePhrase));
    }

    /// <summary>Gets weak references to the dependencies of all instances.</summary>
    public static ConcurrentBag<WeakReference> Dependencies { get; } = [];

    /// <inheritdoc />
    public string Execute(string input)
    {
        return input;
    }
}
