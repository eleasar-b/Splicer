namespace EByte.Splicer.Samples.HostContracts;

/// <summary>Runs a text through every formatter that is currently loaded.</summary>
public interface IPipeline
{
    /// <summary>Gets the changes of the formatter set the pipeline was notified about, e.g. <c>Added UpperCase</c>.</summary>
    IReadOnlyList<string> Changes { get; }

    /// <summary>Applies all current formatters in load order.</summary>
    /// <param name="input">The input text.</param>
    /// <returns>The formatted text.</returns>
    string Run(string input);

    /// <summary>
    /// Wrong on purpose: keeps the current formatters in a field, which keeps their plug-ins in
    /// memory after they are unloaded. Used to demonstrate leak diagnostics.
    /// </summary>
    void KeepFormatters();

    /// <summary>Drops the formatters kept by <see cref="KeepFormatters"/>.</summary>
    void ForgetFormatters();
}
