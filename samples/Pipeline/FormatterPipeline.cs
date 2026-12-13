using EByte.Splicer;
using EByte.Splicer.Samples.Formatting.Contracts;
using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Samples.Pipeline;

/// <summary>
/// Applies all current formatters. It subscribes to <see cref="IExtensions{T}.Changed"/> and never
/// unsubscribes: Splicer removes the handler when this plug-in is unloaded.
/// </summary>
internal sealed class FormatterPipeline : IPipeline
{
    private readonly IExtensions<IFormatter> _formatters;
    private readonly Lock _gateLock = new();
    private readonly List<string> _changes = [];
    private IReadOnlyList<IFormatter>? _kept;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="formatters">All formatters of all loaded plug-ins.</param>
    public FormatterPipeline(IExtensions<IFormatter> formatters)
    {
        _formatters = formatters;
        _formatters.Changed += OnChanged;
    }

    /// <inheritdoc />
    public IReadOnlyList<string> Changes
    {
        get
        {
            lock (_gateLock)
            {
                return [.. _changes];
            }
        }
    }

    /// <inheritdoc />
    public string Run(string input)
    {
        return _formatters.GetAll().Aggregate(input, (text, formatter) => formatter.Format(text));
    }

    /// <inheritdoc />
    public void KeepFormatters()
    {
        _kept = _formatters.GetAll();
    }

    /// <inheritdoc />
    public void ForgetFormatters()
    {
        _kept = null;
    }

    private void OnChanged(object? sender, ExtensionsChangedEventArgs e)
    {
        lock (_gateLock)
        {
            _changes.Add($"{e.Change} {e.PluginKey}");
        }
    }
}
