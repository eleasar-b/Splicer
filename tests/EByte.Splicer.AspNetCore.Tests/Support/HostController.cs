using Microsoft.AspNetCore.Mvc;

namespace EByte.Splicer.AspNetCore.Tests.Support;

/// <summary>A controller of the host itself, which must keep working while plug-ins come and go.</summary>
[ApiController]
public sealed class HostController : ControllerBase
{
    /// <summary>Answers <c>GET /host</c>.</summary>
    /// <returns>Always "host".</returns>
    [HttpGet("/host")]
    public ActionResult<string> Get()
    {
        return Ok("host");
    }
}
