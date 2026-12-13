namespace EByte.Splicer.Samples.HostContracts;

/// <summary>A service the host can get from plug-ins. Lives in the default context (shared).</summary>
public interface ICommand
{
    /// <summary>Runs the command.</summary>
    /// <param name="input">The input text.</param>
    /// <returns>The command's output.</returns>
    string Execute(string input);
}
