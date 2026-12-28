using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

[ApiController]
[Route("api/email-log")]
[Authorize(Policy = ApplicationPolicies.CapitalRead)]
public class EmailLogController : ControllerBase
{
    [HttpGet]
    public IActionResult Get()
    {
        return Ok(new { provider = "httpapi", emails = Array.Empty<object>() });
    }
}
