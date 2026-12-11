// File: src/RBBH.ConnectedParties/API/Controllers/ReportController.cs

using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.Report;
using RBBH.ConnectedParties.Exceptions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

/// <summary>
/// Endpointi za pregled izvještaja i Excel export podataka o pravnim licima.
/// </summary>
[RBBH.ConnectedParties.Helpers.RequireActorEmail]
[ApiController]
[Route("api/reports")]
[Authorize(Policy = ApplicationPolicies.ReportsRead)]
[Produces("application/json")]
public class ReportController : ControllerBase
{
    private readonly IReportService _reportService;
    private readonly IAuditService _auditService;

    public ReportController(IReportService reportService, IAuditService auditService)
    {
        _reportService = reportService;
        _auditService = auditService;
    }

    private ObjectResult ReportBusinessError(BusinessRuleException error, string kind, string period)
    {
        HttpContext.Items["ReportFailureCode"] = error.Code;
        HttpContext.Items["ReportKind"] = kind;
        HttpContext.Items["ReportPeriod"] = period;
        return StatusCode(error.Status, new ProblemDetails
        {
            Status = error.Status,
            Title = error.Message,
            Extensions = { ["code"] = error.Code,
                ["traceId"] = System.Diagnostics.Activity.Current?.TraceId.ToString() ?? HttpContext.TraceIdentifier }
        });
    }

    private string CurrentUser() =>
        RBBH.ConnectedParties.Helpers.AuthenticatedActor.Username(User);

    // ── Dnevni izvještaji ─────────────────────────────────────────────────────

    /// <summary>Kreira dnevni izvještaj za trenutni datum.</summary>
    [HttpPost("daily")]
    [Authorize(Policy = ApplicationPolicies.ReportsGenerate)]
    [ProducesResponseType(typeof(ReportDTO), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GenerateDailyReport([FromQuery] bool regulatory = false)
    {
        var currentUser = CurrentUser();
        try
        {
            var report = regulatory
                ? await _reportService.GenerateRegulatoryDailyAsync(currentUser)
                : await _reportService.GenerateDailyReportAsync(currentUser);
            return CreatedAtAction(nameof(GetDailyReports), report);
        }
        catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested)
        {
            // The caller has gone away. Do not serialize a result or retry a write.
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (BusinessRuleException error) when (error.Code.StartsWith("finance.", StringComparison.Ordinal) ||
                                                  error.Code == "report.no_eligible_clients")
        {
            return ReportBusinessError(error, "Daily", DateTime.UtcNow.ToString("yyyy-MM-dd"));
        }
    }

    /// <summary>
    /// Vraća paginiranu listu dnevnih izvještaja, sortirano od najnovijeg.
    /// </summary>
    [HttpGet("daily")]
    [ProducesResponseType(typeof(ReportListDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetDailyReports(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool regulatory = false)
    {
        var result = regulatory
            ? await _reportService.GetRegulatoryReportsAsync(monthly: false, page, pageSize)
            : await _reportService.GetDailyReportsAsync(page, pageSize);
        return Ok(result);
    }

    // ── Mjesečni izvještaji ───────────────────────────────────────────────────

    [HttpGet("monthly/fba-periods")]
    [Authorize(Policy = ApplicationPolicies.ReportsGenerate)]
    public async Task<IActionResult> GetFbaPeriods([FromServices] IFinanceMonthlySource finance, CancellationToken ct)
    {
        try
        {
            var periods = finance.IsConfigured ? await finance.ListPeriods(ct) : Array.Empty<string>();
            return Ok(new { configured = finance.IsConfigured, periods });
        }
        catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested || ct.IsCancellationRequested)
        {
            HttpContext.Items["FinancePhase"] = "ListPeriods";
            // The caller has gone away. Do not serialize a result or retry a write.
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (BusinessRuleException error) when (error.Code == "finance.source_unavailable")
        {
            return ReportBusinessError(error, "Periods", "-");
        }
    }

    /// <summary>
    /// Kreira mjesečni izvještaj za zadani mjesec.
    /// </summary>
    /// <param name="year">Godina (npr. 2026).</param>
    /// <param name="month">Mjesec (1-12).</param>
    [HttpPost("monthly/{year:int}/{month:int}")]
    [Authorize(Policy = ApplicationPolicies.ReportsGenerate)]
    [ProducesResponseType(typeof(ReportDTO), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GenerateMonthlyReport(int year, int month, [FromQuery] string? format = null, [FromQuery] bool regulatory = false)
    {
        if (month < 1 || month > 12)
            return BadRequest(new { errors = new[] { new { field = "month", message = BackendMessages.Message("errors.report.month.range") } } });

        var today = DateTime.UtcNow.Date;
        if (year < 2000 || year > today.Year)
            return BadRequest(new { errors = new[] { new { field = "year", message = BackendMessages.Message("errors.report.year.invalid") } } });

        if (format is not null)
        {
            if (!string.Equals(format, "fba", StringComparison.OrdinalIgnoreCase))
                return BadRequest();

            if (year == today.Year && month >= today.Month)
                return BadRequest(new ProblemDetails
                {
                    Status = StatusCodes.Status400BadRequest,
                    Title = BackendMessages.Message("errors.report.invalid.period"),
                    Extensions = { ["code"] = "report.invalid_period" }
                });
        }

        var currentUser = CurrentUser();
        try
        {
            var report = format is null
                ? regulatory
                    ? await _reportService.GenerateRegulatoryMonthlyAsync(year, month, currentUser)
                    : await _reportService.GenerateMonthlyReportAsync(year, month, currentUser)
                : await _reportService.GenerateFbaMonthlyAsync(year, month, currentUser);

            return CreatedAtAction(nameof(GetMonthlyReports), report);
        }
        catch (OperationCanceledException) when (HttpContext.RequestAborted.IsCancellationRequested)
        {
            // The caller has gone away. Do not serialize a result or retry a write.
            return StatusCode(StatusCodes.Status499ClientClosedRequest);
        }
        catch (BusinessRuleException error) when (error.Code.StartsWith("finance.", StringComparison.Ordinal) ||
                                                  error.Code is "report.invalid_period" or "report.no_eligible_clients")
        {
            return ReportBusinessError(error, format is null ? "Monthly" : "FBA", $"{year:D4}-{month:D2}");
        }
    }

    /// <summary>Vraća paginiranu listu mjesečnih izvještaja, sortirano od najnovijeg.</summary>
    [HttpGet("monthly")]
    [ProducesResponseType(typeof(ReportListDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetMonthlyReports(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] bool regulatory = false)
    {
        var result = regulatory
            ? await _reportService.GetRegulatoryReportsAsync(monthly: true, page, pageSize)
            : await _reportService.GetMonthlyReportsAsync(page, pageSize);
        return Ok(result);
    }

    // ── Excel Export ──────────────────────────────────────────────────────────

    /// <summary>
    /// Excel export jednog klijenta po poreznom broju ili FBA ID-u.
    /// Vraća .xlsx fajl za download.
    /// </summary>
    /// <param name="identifier">Porezni broj (13 cifara) ili FBA ID (max 10 cifara).</param>
    [HttpGet("export/client/{identifier}")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ExportClient(string identifier)
    {
        var bytes = await _reportService.ExportClientByIdAsync(identifier);
        var fileName = $"klijent_{identifier}_{DateTime.UtcNow:yyyyMMdd}.xlsx";

        var currentUser = CurrentUser();
        await _auditService.LogAsync(new AuditEntry
        {
            TableName = "Report",
            Action = "EXPORT",
            NewValues = System.Text.Json.JsonSerializer.Serialize(new { type = "client", identifier }),
            UserId = RBBH.ConnectedParties.Helpers.AuthenticatedActor.RequireSubject(User),
            Username = currentUser,

        });

        return File(bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    /// <summary>
    /// Excel export svih klijenata s definisanim limitima.
    /// Vraća .xlsx fajl za download.
    /// </summary>
    [HttpGet("export/all-clients")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ExportAllClients()
    {
        var bytes = await _reportService.ExportAllClientsWithLimitsAsync();
        var fileName = $"svi_klijenti_{DateTime.Now:yyyyMMdd_HHmm}.xlsx";

        var currentUser = CurrentUser();
        await _auditService.LogAsync(new AuditEntry
        {
            TableName = "Report",
            Action = "EXPORT",
            NewValues = System.Text.Json.JsonSerializer.Serialize(new { type = "all-clients" }),
            UserId = RBBH.ConnectedParties.Helpers.AuthenticatedActor.RequireSubject(User),
            Username = currentUser,

        });

        return File(bytes,
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
            fileName);
    }

    [HttpGet("export/generated/{reportId:long}")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public async Task<IActionResult> ExportGenerated(long reportId)
    {
        var bytes = await _reportService.ExportGeneratedReportAsync(reportId);

        var currentUser = CurrentUser();
        await _auditService.LogAsync(new AuditEntry
        {
            TableName = "Report",
            Action = "EXPORT",
            NewValues = System.Text.Json.JsonSerializer.Serialize(new { type = "generated" }),
            UserId = RBBH.ConnectedParties.Helpers.AuthenticatedActor.RequireSubject(User),
            Username = currentUser,

        });

        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"izvjestaj_{reportId}.xlsx");
    }
}
