using EByte.Splicer.Samples.HostContracts;

namespace EByte.Splicer.Tests.Support;

/// <summary>Takes a required, an optional and a "many" service, for the service type scan.</summary>
/// <param name="greetingPhrase">Required.</param>
/// <param name="pipeline">Optional, being nullable.</param>
/// <param name="commands">Many.</param>
internal sealed class ScannedService(IGreetingPhrase greetingPhrase, IPipeline? pipeline, IEnumerable<ICommand> commands) : ScannedPipelineBase
{
    /// <summary>Gets the services, so the parameters are used.</summary>
    public object?[] Services => [greetingPhrase, pipeline, commands];
}
