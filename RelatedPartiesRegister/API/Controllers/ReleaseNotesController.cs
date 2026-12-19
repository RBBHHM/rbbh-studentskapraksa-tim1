using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Helpers;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

/// <summary>Deployment release notes stored in the application database.</summary>
[ApiController]
[Route("api/release-notes")]
[Authorize(Policy = ApplicationPolicies.ApplicationAccess)]
public sealed class ReleaseNotesController(TrackedReleaseService tracked, ILogger<ReleaseNotesController> logger) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Get([FromQuery] string environment = "uat", CancellationToken ct = default)
    {
        var normalized = environment.Trim().ToLowerInvariant();
        if (normalized is not ("uat" or "prod"))
            return BadRequest(new { code = "release_notes.invalid_environment" });

        // Compatibility endpoint for older IIS portals. Never contact external GitHub from OCP.
        var page = await tracked.ListAsync(normalized, 1, ct);
        return Ok(new { items = page.Items.Select(row => new
        {
            tag = row.Version, title = row.Version, body = "", publishedAt = row.CreatedAt,
            url = "", environment = normalized
        }) });
    }

    [HttpGet("tracked")]
    public async Task<IActionResult> ListTracked([FromQuery] string environment = "uat", [FromQuery] int page = 1,
        CancellationToken ct = default)
    {
        if (!TrackedReleaseService.IsEnvironment(environment) || page is < 1 or > 1000000) return BadRequest();
        return Ok(await tracked.ListAsync(environment, page, ct));
    }

    [HttpGet("tracked/{id:long}")]
    public async Task<IActionResult> Details(long id, CancellationToken ct)
    {
        var result = await tracked.DetailsAsync(id, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("tracked/{environment}/{version}")]
    public async Task<IActionResult> Find(string environment, string version, CancellationToken ct)
    {
        if (!TrackedReleaseService.IsEnvironment(environment) || version.Length > 50) return BadRequest();
        var result = await tracked.FindAsync(environment, version, ct);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpPut("tracked/{id:long}")]
    [Authorize(Policy = ApplicationPolicies.ReleaseNotesWrite)]
    public async Task<IActionResult> Edit(long id, EditReleaseNotes input, CancellationToken ct)
    {
        logger.LogInformation("Release comment update received. TraceId {TraceId}", System.Diagnostics.Activity.Current?.TraceId.ToString());
        try
        {
            var result = await tracked.UpdateAsync(id, input, AuthenticatedActor.Username(User), ct);
            if (result is null) return NotFound();
            logger.LogInformation("Release comment update saved. TraceId {TraceId}", System.Diagnostics.Activity.Current?.TraceId.ToString());
            return Ok(result);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException error)
        {
            logger.LogError("Release comment database update failed. SqlNumber {SqlNumber}. TraceId {TraceId}",
                (error.InnerException as Microsoft.Data.SqlClient.SqlException)?.Number, System.Diagnostics.Activity.Current?.TraceId.ToString());
            throw;
        }
    }
}
