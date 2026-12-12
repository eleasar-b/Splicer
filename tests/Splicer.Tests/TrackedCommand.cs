using System.Collections.Concurrent;
using Samples.HostContracts;

namespace Splicer.Tests;

/// <summary>A transient host command with a disposable dependency, which it remembers weakly.</summary>
internal sealed class TrackedCommand : ICommand
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="dependency">A disposable transient; the scope that created it keeps it until disposed.</param>
    public TrackedCommand(DisposablePhrase dependency) => Dependencies.Add(new WeakReference(dependency));

    /// <summary>Gets weak references to the dependencies of all instances.</summary>
    public static ConcurrentBag<WeakReference> Dependencies { get; } = [];

    /// <inheritdoc />
    public string Execute(string input) => input;
}
