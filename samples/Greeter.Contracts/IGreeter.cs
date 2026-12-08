namespace Greeter.Contracts;

/// <summary>Schnittstelle, die das Greeter-Plug-in anderen Plug-ins anbietet.</summary>
public interface IGreeter
{
    string Greet(string name);
}
