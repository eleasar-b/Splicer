[assembly: Splicer.SplicerContract]

namespace Greeter.Contracts;

/// <summary>Interface that the Greeter plug-in offers to other plug-ins.</summary>
public interface IGreeter
{
    /// <summary>Creates a greeting.</summary>
    /// <param name="name">Who to greet.</param>
    /// <returns>The greeting.</returns>
    string Greet(string name);
}
