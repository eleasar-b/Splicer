namespace EByte.Splicer.Samples.HostContracts;

/// <summary>A service the host registers and plug-ins inject.</summary>
public interface IGreetingPhrase
{
    /// <summary>Gets the greeting, e.g. "Hello".</summary>
    string Phrase { get; }
}
