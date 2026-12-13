using System.Runtime.CompilerServices;
using EByte.Splicer;
using EByte.Splicer.Smoke.HostContracts;

namespace EByte.Splicer.Smoke.Host;

/// <summary>Loads the smoke-test plug-ins from the packages, uses them and unloads them.</summary>
internal static class SmokeTest
{
    /// <summary>Prints how to call the program.</summary>
    /// <returns>The exit code 2.</returns>
    public static int Usage()
    {
        Console.Error.WriteLine("Usage: Smoke.Host <plug-in directory>");
        return 2;
    }

    /// <summary>Runs the smoke test.</summary>
    /// <param name="pluginDirectory">The folder with one sub-folder per plug-in.</param>
    /// <returns>0 on success, 1 on failure.</returns>
    public static int Run(string pluginDirectory)
    {
        var splicerOptions = new SplicerOptions();
        splicerOptions.SharedAssemblies.Add("Smoke.HostContracts");
        using var pluginHost = new PluginHost(splicerOptions);

        var output = LoadAndExecute(pluginHost, pluginDirectory);
        Console.WriteLine($"Shouter says: {output}");
        if (output != "HELLO, NUGET!")
        {
            return Fail($"unexpected output '{output}'");
        }

        var unloadResult = pluginHost.Unload("Smoke.Greeter");
        Console.WriteLine($"Unloaded: {string.Join(", ", unloadResult.UnloadedPlugins)}");
        if (unloadResult.UnloadedPlugins.Count != 2)
        {
            return Fail("unloading Smoke.Greeter did not unload Smoke.Shouter as well");
        }

        if (!unloadResult.WaitForCollection(TimeSpan.FromSeconds(10)))
        {
            return Fail($"still in memory: {string.Join(", ", unloadResult.StillAlive)}");
        }

        Console.WriteLine("Smoke test passed: plug-ins loaded, used and fully unloaded.");
        return 0;
    }

    /// <summary>Touches plug-in types; not inlined so no reference survives on the caller's stack.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string LoadAndExecute(PluginHost pluginHost, string pluginDirectory)
    {
        pluginHost.LoadAll(pluginDirectory);
        var command = pluginHost.GetServices<ICommand>().Single();
        return command.Execute("NuGet");
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine($"Smoke test failed: {message}");
        return 1;
    }
}
