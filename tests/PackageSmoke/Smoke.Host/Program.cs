namespace EByte.Splicer.Smoke.Host;

/// <summary>Runs the end-to-end test of the packages.</summary>
internal sealed class Program
{
    private Program()
    {
    }

    /// <summary>Runs the smoke test against a plug-in folder.</summary>
    /// <param name="args">The plug-in folder, as the only argument.</param>
    /// <returns>The exit code: 0 when the test passed.</returns>
    public static int Main(string[] args)
    {
        return args.Length == 1 ? SmokeTest.Run(args[0]) : SmokeTest.Usage();
    }
}
