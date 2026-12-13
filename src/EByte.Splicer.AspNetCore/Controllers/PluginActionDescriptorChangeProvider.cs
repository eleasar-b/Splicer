using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Primitives;

namespace EByte.Splicer.AspNetCore.Controllers;

/// <summary>Tells MVC to rebuild its actions after a plug-in's controllers were added or removed.</summary>
internal sealed class PluginActionDescriptorChangeProvider : IActionDescriptorChangeProvider, IDisposable
{
    private readonly Lock _gate = new();
    private CancellationTokenSource _changed = new();

    /// <inheritdoc />
    public IChangeToken GetChangeToken()
    {
        lock (_gate)
        {
            return new CancellationChangeToken(_changed.Token);
        }
    }

    /// <summary>Signals the change. MVC rebuilds its actions and endpoints right away.</summary>
    public void NotifyChanged()
    {
        CancellationTokenSource changed;
        lock (_gate)
        {
            changed = _changed;
            _changed = new CancellationTokenSource();
        }

        changed.Cancel();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            _changed.Dispose();
        }
    }
}
