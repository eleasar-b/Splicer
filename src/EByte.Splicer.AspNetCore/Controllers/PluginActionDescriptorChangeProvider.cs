using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Primitives;

namespace EByte.Splicer.AspNetCore.Controllers;

/// <summary>Tells MVC to rebuild its actions after a plug-in's controllers were added or removed.</summary>
internal sealed class PluginActionDescriptorChangeProvider : IActionDescriptorChangeProvider, IDisposable
{
    private readonly Lock _gateLock = new();
    private CancellationTokenSource _changedCancellationTokenSource = new();

    /// <inheritdoc />
    public IChangeToken GetChangeToken()
    {
        lock (_gateLock)
        {
            return new CancellationChangeToken(_changedCancellationTokenSource.Token);
        }
    }

    /// <summary>Signals the change. MVC rebuilds its actions and endpoints right away.</summary>
    public void NotifyChanged()
    {
        CancellationTokenSource changedCancellationTokenSource;
        lock (_gateLock)
        {
            changedCancellationTokenSource = _changedCancellationTokenSource;
            _changedCancellationTokenSource = new CancellationTokenSource();
        }

        changedCancellationTokenSource.Cancel();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gateLock)
        {
            _changedCancellationTokenSource.Dispose();
        }
    }
}
