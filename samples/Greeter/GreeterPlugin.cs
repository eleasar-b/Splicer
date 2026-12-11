using Greeter.Contracts;
using Microsoft.Extensions.DependencyInjection;
using Samples.HostContracts;
using Splicer;

namespace Greeter;

public sealed class GreeterPlugin : IPlugin
{
    public void ConfigureServices(IServiceCollection services)
        => services.AddSingleton<IGreeter, GreeterService>();
}

/// <summary>Injects a host service and is disposed together with the plug-in's container.</summary>
internal sealed class GreeterService(IGreetingPhrase phrase) : IGreeter, IDisposable
{
    public string Greet(string name) => $"{phrase.Phrase}, {name}!";
    public void Dispose() => HostEvents.ReportDisposed();
}
