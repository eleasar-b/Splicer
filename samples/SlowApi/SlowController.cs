using EByte.Splicer;
using EByte.Splicer.Samples.HostContracts;
using Microsoft.AspNetCore.Mvc;

namespace EByte.Splicer.Samples.SlowApi;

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

    /// <summary>Waits, then lists the host's commands through <see cref="IExtensions{T}"/>.</summary>
    /// <param name="milliseconds">How long to wait first.</param>
    /// <param name="commands">All plug-ins' commands.</param>
    /// <returns>How many commands were found.</returns>
    [HttpGet("extensions/{milliseconds:int}")]
    public async Task<string> GetExtensions(int milliseconds, [FromServices] IExtensions<ICommand> commands)
    {
        SlowRequests.Started.Release();
        await Task.Delay(milliseconds, HttpContext.RequestAborted);
        var count = commands.GetAll().Count;
        SlowRequests.Finished.Release();
        return $"Found {count} commands";
    }
}
