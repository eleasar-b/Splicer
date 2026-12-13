using System.Text;

namespace EByte.Splicer.Diagnostics;

/// <summary>Explains why an unloaded plug-in is still in memory.</summary>
/// <param name="PluginKey">The plug-in key.</param>
/// <param name="Causes">The reference chains found. Empty if none was found.</param>
/// <param name="IsComplete">False if the search stopped early because the object graph was too large.</param>
public sealed record LeakReport(string PluginKey, IReadOnlyList<LeakCause> Causes, bool IsComplete)
{
    /// <summary>Gets a summary of the report, or an explanation of what else can hold a plug-in if no cause was found.</summary>
    public string Summary => Causes.Count > 0
        ? $"Plug-in '{PluginKey}' is still in memory: {string.Join(" ", Causes.Select(c => c.Description))}"
        : $"Plug-in '{PluginKey}' is still in memory, but no reference was found from shared static fields, " +
          "events, timers, the thread pool, host services or other plug-ins. It is probably held by a thread " +
          "that is still running plug-in code, a thread-static field, a ConditionalWeakTable or DependentHandle, " +
          "a static field of a closed generic type, a delegate or event handler whose delegate type the plug-in " +
          "defines, a GCHandle or native code. Make sure IPlugin.OnStopping " +
          "stops all threads. 'dotnet-dump analyze' with 'gcroot' shows the exact root.";

    /// <summary>Returns the summary followed by each cause's path.</summary>
    /// <returns>A multi-line text.</returns>
    public override string ToString()
    {
        var textStringBuilder = new StringBuilder(Summary);
        foreach (var leakCause in Causes)
        {
            textStringBuilder.AppendLine().Append("  ").Append(leakCause.Kind).Append(": ").Append(leakCause.Path);
        }

        if (!IsComplete)
        {
            textStringBuilder.AppendLine().Append("  (The search stopped early; there may be more causes.)");
        }

        return textStringBuilder.ToString();
    }
}
