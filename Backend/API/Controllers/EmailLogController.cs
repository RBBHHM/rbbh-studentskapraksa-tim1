using RBBH.ConnectedParties.BL.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

[ApiController]
[Route("api/email-log")]
[Authorize(Policy = ApplicationPolicies.CapitalRead)]
public class EmailLogController(
    EmailLogStore store,
    IConfiguration configuration,
    IHostEnvironment? environment = null) : ControllerBase
{
    [HttpGet]
    public IActionResult Get([FromQuery] string? audience = null)
    {
        var language = Request.Headers.AcceptLanguage.ToString();
        var provider = (configuration.GetSection("Email").Get<EmailSettings>() ?? new()).IsEmpty ? "demo" : "httpapi";

        IReadOnlyList<RBBH.ConnectedParties.BL.Services.EmailLogEntry> emails = [];
        // Raw mail preview is an isolated Development facility, never a production inbox.
        if (environment?.IsDevelopment() == true && provider.Equals("demo", StringComparison.OrdinalIgnoreCase))
        {
            emails = string.IsNullOrWhiteSpace(audience)
                ? store.GetAll()
                : store.GetForAudience(audience);
            var email = User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value;
            emails = emails.Where(entry => !string.IsNullOrWhiteSpace(email) &&
                string.Equals(entry.To, email, StringComparison.OrdinalIgnoreCase)).ToList();
        }

        return Ok(new
        {
            provider,
            emails = emails.Select(e => new
            {
                id        = e.Id,
                to        = e.To,
                subject   = e.Subject,
                htmlBody  = e.HtmlBody,
                sentAt    = e.SentAt,
                audience  = e.Audience,
                purpose = BackendMessages.Display(e.Audience switch
                {
                    "administrators" => "mail.log.administrators",
                    "requester" => "mail.log.requester",
                    "broadcast" => "mail.log.broadcast",
                    _ => "mail.log.application"
                }, "", language),
                deliveryStatus = BackendMessages.Display("mail.log.recorded", "", language),
                requestId = e.RequestId
            })
        });
    }
}
