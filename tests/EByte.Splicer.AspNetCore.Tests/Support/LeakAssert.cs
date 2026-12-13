namespace EByte.Splicer.AspNetCore.Tests.Support;

/// <summary>Asserts that unloaded plug-ins leave memory, with the leak report if they do not.</summary>
internal static class LeakAssert
{
    /// <summary>Waits until the unloaded plug-ins are collected and fails with the leak report otherwise.</summary>
    /// <param name="unloadResult">The unload result.</param>
    /// <returns>A task that completes when the check is done.</returns>
    public static async Task CollectedAsync(UnloadResult unloadResult)
    {
        // Continues on a fresh thread-pool stack. The awaits before often complete inline, deep in a
        // test-server response; that finished frame would otherwise stay below this method and keep
        // the last request's HttpContext, and with it the plug-in, reachable. A real server does not
        // hand its HttpContext to the client.
        await Task.Yield();
        if (!unloadResult.WaitForCollection(WebTestHost.CollectionTimeout))
        {
            Assert.Fail(string.Join(Environment.NewLine, unloadResult.DiagnoseLeaks().Select(r => r + Environment.NewLine + string.Join(Environment.NewLine, r.Causes.Select(c => c.Path)))));
        }
    }
}
