using EByte.Splicer.Smoke.HostBase;

namespace EByte.Splicer.Smoke.HostContracts;

/// <summary>A command that the host looks up in all loaded plug-ins.</summary>
public interface ICommand : IHostExtension
{
    /// <summary>Runs the command.</summary>
    /// <param name="input">The input text.</param>
    /// <returns>The result.</returns>
    string Execute(string input);
}
