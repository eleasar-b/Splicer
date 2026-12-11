using Greeter.Contracts;
using Splicer;

namespace Greeter;

public sealed class GreeterPlugin : IPlugin
{
    public void Start(IPluginContext context) => context.Provide<IGreeter>(new GreeterService());
    public void Stop() { }

    private sealed class GreeterService : IGreeter
    {
        public string Greet(string name) => $"Hello, {name}!";
    }
}
