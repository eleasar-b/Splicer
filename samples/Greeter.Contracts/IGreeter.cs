[assembly: Splicer.SplicerContract]

namespace Greeter.Contracts;

/// <summary>Interface that the Greeter plug-in offers to other plug-ins.</summary>
public interface IGreeter
{
    string Greet(string name);
}
