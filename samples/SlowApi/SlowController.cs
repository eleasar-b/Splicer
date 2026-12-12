using Microsoft.AspNetCore.Mvc;
using Samples.HostContracts;

namespace SlowApi;

/// <summary>Answers <c>GET /slow/{milliseconds}</c> after the given delay.</summary>
[ApiController]
[Route("slow")]
public sealed class SlowController : ControllerBase
{
    /// <summary>Waits and answers.</summary>
    /// <param name="milliseconds">How long to wait.</param>
    /// <returns>A short text.</returns>
    [HttpGet("{milliseconds:int}")]
    public async Task<string> Get(int milliseconds)
    {
        SlowRequests.Started.Release();
        await Task.Delay(milliseconds, HttpContext.RequestAborted);
        SlowRequests.Finished.Release();
        return $"Waited {milliseconds} ms";
    }
}
