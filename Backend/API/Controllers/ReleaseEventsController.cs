using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

[ApiController]
[Route("api/release-events")]
[Authorize(Policy = ApplicationPolicies.ReleaseIngest)]
public sealed class ReleaseEventsController(TrackedReleaseService releases) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(8 * 1024 * 1024)]
    public async Task<IActionResult> Register(CancellationToken ct)
    {
        RegisterTrackedRelease? input;
        try { input = await Request.ReadFromJsonAsync<RegisterTrackedRelease>(ct); }
        catch (System.Text.Json.JsonException) { return BadRequest(); }
        catch (InvalidOperationException) { return BadRequest(); }
        if (input is null) return BadRequest();

        var created = await releases.RegisterAsync(input, ct);
        return Ok(new { created });
    }

}
