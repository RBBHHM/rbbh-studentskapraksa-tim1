using RBBH.ConnectedParties.API.Controllers.BaseController;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.Limiti;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using RBBH.ConnectedParties.Helpers.Excel;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

/// <summary>
/// CRUD API za upravljanje limitima.
/// </summary>
[RBBH.ConnectedParties.Helpers.RequireActorEmail]
[ApiController]
[Route("api/limiti")]
[Authorize]
public class LimitController(ILimitService limitService, IAuditService auditService) : BaseResuItController
{
    private readonly ILimitService _limitService = limitService;
    private readonly IAuditService _auditService = auditService;

    /// <summary>Vraća sve limite, opcionalno filtrirano po pravnom licu ili matičnom broju.</summary>
    [HttpGet]
    [Authorize(Policy = ApplicationPolicies.LimitsRead)]
    [ProducesResponseType(typeof(List<LimitResponseDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<LimitResponseDTO>>> GetAll([FromQuery] long? legalEntityId = null, [FromQuery] string? matbroj = null, [FromQuery] DateTime? asOf = null)
    {
        var result = asOf.HasValue ? await _limitService.GetAsOf(legalEntityId, matbroj, asOf.Value, HttpContext.RequestAborted)
            : await _limitService.GetAll(legalEntityId, matbroj);
        return HandleResult(result);
    }

    [HttpGet("page"), Authorize(Policy = ApplicationPolicies.LimitsRead)]
    public Task<BL.Services.ReferencePage<LimitResponseDTO>> Page(CancellationToken ct, long? legalEntityId = null, string? search = null, int page = 1, int pageSize = 20, DateTime? asOf = null) =>
        _limitService.Page(legalEntityId, search, page, pageSize, ct, asOf);

    /// <summary>
    /// Izvoz limita u Excel. Ako je zadan legalEntityId/matbroj, izvozi samo tog klijenta;
    /// u suprotnom izvozi sve klijente koji imaju limite, sa svim podacima iz Regulatornog izvještavanja.
    /// </summary>
    [HttpGet("export")]
    [Authorize(Policy = ApplicationPolicies.LimitsRead)]
    public async Task<IActionResult> Export([FromQuery] long? legalEntityId = null, [FromQuery] string? matbroj = null, [FromQuery] DateTime? asOf = null)
    {
        var result = await _limitService.ExportData(legalEntityId, matbroj, asOf, HttpContext.RequestAborted);
        if (!result.IsSuccessful) return HTTPExceptiontFromResult(result).Result!;
        var bytes = RegistryExcelExporter.Create(
            BackendMessages.Message("workbook.export.limit.sheet"),
            [BackendMessages.Message("common.name"), BackendMessages.Message("person.residency"), BackendMessages.Message("common.fba.id"),
                BackendMessages.Message("common.tax.number"), BackendMessages.Message("workbook.export.legal.maticni.broj"), BackendMessages.Message("workbook.export.legal.matbroj"),
                BackendMessages.Message("workbook.export.limit.type"), BackendMessages.Message("workbook.export.limit.approved"),
                BackendMessages.Message("workbook.export.limit.max.expected.utilization"), BackendMessages.Message("workbook.export.limit.expected.utilization.deadline"),
                BackendMessages.Message("common.comment"), BackendMessages.Message("workbook.export.capital.regulatory"), BackendMessages.Message("workbook.export.capital.core"),
                BackendMessages.Message("workbook.export.capital.date"), BackendMessages.Message("common.created.by"), BackendMessages.Message("common.created.at"),
                BackendMessages.Message("common.modified.by"), BackendMessages.Message("common.modified.at")],
            result.Value.Select(item => (IReadOnlyList<object?>)
            [item.Naziv, item.IsResident ? BackendMessages.Message("person.resident") : BackendMessages.Message("person.nonresident"), item.FbaId, item.TaxNumber, item.MaticniBroj, item.Matbroj, item.TipLimita, item.OdobreniLimit, item.MaksimalnaOcekivanaUtilizacija, item.RokOcekivaneUtilizacije, item.Komentar, item.RegulatorniKapital, item.OsnovniKapital, item.DatumKapitala, item.CreatedBy, item.CreatedAt, item.ModifiedBy, item.ModifiedAt]));
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"limiti-{DateTime.UtcNow:yyyyMMdd-HHmm}.xlsx");
    }

    /// <summary>Vraća jedan limit po ID-u.</summary>
    [HttpGet("{id:int}")]
    [Authorize(Policy = ApplicationPolicies.LimitsRead)]
    [ProducesResponseType(typeof(LimitResponseDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LimitResponseDTO>> GetByID([FromRoute] int id)
    {
        var result = await _limitService.GetByID(id);
        return HandleResult(result);
    }

    /// <summary>Kreira novi limit.</summary>
    [HttpPost]
    [Authorize(Policy = ApplicationPolicies.LimitsCreate)]
    [ProducesResponseType(typeof(LimitResponseDTO), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<LimitResponseDTO>> Create([FromBody] CreateLimitDTO dto)
    {
        var korisnik = GetKorisnik();
        var result = await _limitService.Create(dto, korisnik);

        if (result.IsSuccessful)
        {
            return Created($"{Request.Path}/{result.Value.Id}", result.Value);
        }

        return HTTPExceptiontFromResult(result);
    }

    /// <summary>Ažurira postojeći limit.</summary>
    [HttpPut("{id:int}")]
    [Authorize(Policy = ApplicationPolicies.LimitsEdit)]
    [ProducesResponseType(typeof(LimitResponseDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<LimitResponseDTO>> Update([FromRoute] int id, [FromBody] UpdateLimitDTO dto)
    {
        var korisnik = GetKorisnik();
        var result = await _limitService.Update(id, dto, korisnik);


        return HandleResult(result);
    }

    /// <summary>Briše limit.</summary>
    [HttpDelete("{id:int}")]
    [Authorize(Policy = ApplicationPolicies.LimitsDelete)]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<bool>> Delete([FromRoute] int id)
    {
        var result = await _limitService.Delete(id, GetKorisnik());

        if (result.IsSuccessful)
        {
            var korisnik = GetKorisnik();
            return Ok(new { message = BackendMessages.Message("messages.limits.deleted") });
        }

        return HTTPExceptiontFromResult(result);
    }

    [HttpGet("import/template")]
    [Authorize(Policy = ApplicationPolicies.LimitsCreate)]
    public IActionResult DownloadImportTemplate() => File(
        BL.Services.LimitService.CreateImportTemplate(), RegistryExcelExporter.WorkbookContentType, "predlozak-limiti.xlsx");

    [HttpPost("import"), Authorize(Policy = ApplicationPolicies.LimitsCreate), Consumes("multipart/form-data")]
    public async Task<IActionResult> Import(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length is <= 0 or > 10 * 1024 * 1024 || !file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new ProblemDetails { Status = 400, Title = BackendMessages.Message("errors.workbook.upload") });
        using var stream = file.OpenReadStream(); return Ok(await _limitService.Import(stream, GetKorisnik(), ct));
    }

    // ─── Helper ─────────────────────────────────────────────────────────────

    private string GetKorisnik()
    {
        return RBBH.ConnectedParties.Helpers.AuthenticatedActor.Username(User);
    }
}
