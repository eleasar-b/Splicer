namespace EByte.Splicer.Smoke.Greeter.Contracts;

/// <summary>The service that the Greeter plug-in offers to other plug-ins.</summary>
public interface IGreeter
{
    /// <summary>Greets someone.</summary>
    /// <param name="name">Who to greet.</param>
    /// <returns>The greeting.</returns>
    string Greet(string name);
}
