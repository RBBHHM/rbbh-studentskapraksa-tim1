using RBBH.ConnectedParties.API.Controllers.BaseController;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.Report;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using RBBH.ConnectedParties.Helpers.Excel;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

/// <summary>
/// API za kapital banke s historijom po datumu važenja.
/// </summary>
[RBBH.ConnectedParties.Helpers.RequireActorEmail]
[ApiController]
[Route("api/capital")]
[Authorize]
public class CapitalController(ICapitalService capitalService) : BaseResuItController
{
    private readonly ICapitalService _capitalService = capitalService;

    /// <summary>Vraća poznati kapital koji važi danas, ili nema sadržaja ako nije poznat.</summary>
    [HttpGet]
    [Authorize(Policy = ApplicationPolicies.CapitalRead)]
    [ProducesResponseType(typeof(CapitalDTO), StatusCodes.Status200OK)]
    public async Task<ActionResult<CapitalDTO?>> Get()
    {
        var result = await _capitalService.Get();
        return HandleResult(result);
    }

    [HttpGet("as-of"), Authorize(Policy = ApplicationPolicies.CapitalRead)]
    public async Task<ActionResult<CapitalDTO?>> AsOf([FromQuery] DateTime date, CancellationToken ct)
    {
        if (!Request.Query.ContainsKey("date")) return BadRequest(new ProblemDetails { Status = 400, Title = BackendMessages.Message("errors.capital.date.required") });
        return HandleResult(await _capitalService.AsOf(date, ct));
    }

    [HttpGet("history"), Authorize(Policy = ApplicationPolicies.CapitalRead)]
    public Task<BL.Services.ReferencePage<CapitalHistoryDTO>> History(CancellationToken ct, int page = 1, int pageSize = 20) =>
        _capitalService.History(page, pageSize, ct);

    /// <summary>Izvoz svih zabilježenih perioda kapitala u Excel.</summary>
    [HttpGet("export")]
    [Authorize(Policy = ApplicationPolicies.CapitalRead)]
    public async Task<IActionResult> Export(CancellationToken ct)
    {
        var history = await _capitalService.ExportHistory(ct);
        var bytes = RegistryExcelExporter.Create(
            "Kapital",
            ["Osnovni kapital", "Regulatorni kapital", "Dopunski kapital", "Vrijedi od", "Vrijedi do"],
            history.Select(item => (IReadOnlyList<object?>)
                [item.CoreCapital, item.RegulatoryCapital, item.SupplementaryCapital, item.EffectiveDate, item.ValidTill]),
            includeTitle: true);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"kapital-{DateTime.UtcNow:yyyyMMdd-HHmm}.xlsx");
    }

    /// <summary>Dodaje nepromjenjivu reviziju kapitala (Regulatorni/Osnovni/Dopunski + datum).</summary>
    [HttpPut]
    [Authorize(Policy = ApplicationPolicies.CapitalEdit)]
    [ProducesResponseType(typeof(CapitalDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<CapitalDTO>> Upsert([FromBody] UpdateCapitalDTO dto)
    {
        var korisnik = GetKorisnik();
        var result = await _capitalService.Upsert(dto, korisnik);
        return HandleResult(result);
    }

    [HttpPost]
    [Authorize(Policy = ApplicationPolicies.CapitalEdit)]
    public async Task<ActionResult<CapitalDTO>> Create([FromBody] UpdateCapitalDTO dto) =>
        HandleResult(await _capitalService.Upsert(dto, GetKorisnik(), create: true));

    // ─── Helper ─────────────────────────────────────────────────────────────

    private string GetKorisnik()
    {
        return RBBH.ConnectedParties.Helpers.AuthenticatedActor.Username(User);
    }
}
