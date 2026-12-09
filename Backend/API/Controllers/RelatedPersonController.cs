using RBBH.ConnectedParties.API.Controllers.BaseController;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO;
using RBBH.ConnectedParties.DL.DTO.RelatedPersons;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using RBBH.ConnectedParties.Helpers.Excel;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

/// <summary>
/// API za evidenciju povezanih fizičkih lica i njihovih članova porodice.
///
/// Povezano fizičko lice se kreira u statusu Draft. Identifikacija zavisi od rezidentnosti:
/// - Rezident: obavezan JMBG (13 cifara, validna kontrolna cifra).
/// - Nerezident: JMBG nije obavezan; obavezan je broj pasoša ili FBA ID.
///
/// Članovi porodice se vežu za matično lice. Ako je postavljena izjava o nepostojanju
/// članova porodice (DeclarationNoFamilyMembers = true), unos novih članova nije dozvoljen.
/// Endpoint /family-tree vraća hijerarhijski prikaz porodice.
/// </summary>
[RBBH.ConnectedParties.Helpers.RequireActorEmail]
[ApiController]
[Route("api/related-persons")]
[Authorize(Policy = ApplicationPolicies.PhysicalPersonsRead)]
public class RelatedPersonController(
    IRelatedPersonService relatedPersonService,
    IAuditService auditService) : BaseResuItController
{
    private readonly IRelatedPersonService _relatedPersonService = relatedPersonService;
    private readonly IAuditService _auditService = auditService;

    // ─── RelatedPerson — READ ───────────────────────────────────────────────

    /// <summary>Vraća listu svih povezanih fizičkih lica (skraćeni prikaz).</summary>
    [HttpGet]
    [ProducesResponseType(typeof(List<RelatedPersonSummaryDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<RelatedPersonSummaryDTO>>> GetAll()
    {
        var result = await _relatedPersonService.GetAll();
        return HandleResult(result);
    }

    /// <summary>Vraća listu svih povezanih fizičkih lica s punim podacima (za export).</summary>
    [HttpGet("detailed")]
    [ProducesResponseType(typeof(List<RelatedPersonResponseDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<RelatedPersonResponseDTO>>> GetAllDetailed()
    {
        var result = await _relatedPersonService.GetAllDetailed();
        return HandleResult(result);
    }

    /// <summary>Vraća jedno povezano fizičko lice po ID-u (puni prikaz).</summary>
    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(RelatedPersonResponseDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RelatedPersonResponseDTO>> GetById([FromRoute] long id)
    {
        var result = await _relatedPersonService.GetById(id);
        return HandleResult(result);
    }

    [HttpGet("{id:long}/relationship-tree")]
    public async Task<ActionResult<List<RelatedPersonTreeNodeDTO>>> GetRelationshipTree([FromRoute] long id)
    {
        var result = await _relatedPersonService.GetRelationshipTree(id);
        return HandleResult(result);
    }

    [HttpGet("check-duplicate")]
    public async Task<ActionResult<DuplicateIdentityResponseDTO>> CheckDuplicate(
        [FromQuery] string? jmbg,
        [FromQuery] string? passportNumber,
        [FromQuery] string? fbaId,
        [FromQuery] long? excludeId = null)
        => Ok(await _relatedPersonService.CheckDuplicateIdentity(jmbg, passportNumber, fbaId, excludeId));

    [HttpGet("page")]
    public Task<BL.Services.ReferencePage<RelatedPersonSummaryDTO>> Page(CancellationToken ct, string? search = null, int page = 1, int pageSize = 20, bool expiringSoon = false, bool expired = false) =>
        _relatedPersonService.Page(search, page, pageSize, ct, expiringSoon, expired);

    [HttpGet("export")]
    public async Task<IActionResult> Export()
    {
        var result = await _relatedPersonService.ExportData(HttpContext.RequestAborted);
        if (!result.IsSuccessful) return HTTPExceptiontFromResult(result).Result!;
        var bytes = RegistryExcelExporter.Create(
            RegistryExcelExporter.PhysicalTitle,
            RegistryExportOrder.Physical<string>([BackendMessages.Message("common.first.name"), BackendMessages.Message("common.last.name"),
                BackendMessages.Message("person.residency"), BackendMessages.Message("workbook.export.person.jmbg"), BackendMessages.Message("workbook.export.person.passport.number"),
                BackendMessages.Message("common.fba.id"), BackendMessages.Message("workbook.export.legal.connection.basis"), BackendMessages.Message("workbook.export.person.special.relation.basis"),
                BackendMessages.Message("common.date.from"), BackendMessages.Message("common.date.to"), BackendMessages.Message("workbook.export.person.no.family.declaration"),
                BackendMessages.Message("workbook.export.legal.connected.with.bank"), BackendMessages.Message("workbook.export.person.special.relationship.with.bank"),
                BackendMessages.Message("workbook.export.person.special.contract"), BackendMessages.Message("workbook.export.person.malus.clawback"),
                BackendMessages.Message("workbook.export.person.identified.staff"), BackendMessages.Message("workbook.export.person.related.jmbg"),
                BackendMessages.Message("workbook.export.person.related.passport"), BackendMessages.Message("workbook.export.person.related.fba.id"),
                BackendMessages.Message("common.status"), BackendMessages.Message("common.created.by"), BackendMessages.Message("common.created.at"),
                BackendMessages.Message("common.modified.by"), BackendMessages.Message("common.modified.at"), BackendMessages.Message("workbook.export.person.special.relation.basis.description"),
                BackendMessages.Message("workbook.export.person.related.name"), BackendMessages.Message("workbook.export.person.relation.basis.description"),
                BackendMessages.Message("common.verified.by"), BackendMessages.Message("common.verified.at")]),
            result.Value.Select(item => RegistryExportOrder.Physical<object?>(
            [item.FirstName, item.LastName, item.ResidencyLabel, item.JMBG, item.PassportNumber, item.FBAId, item.RelationBasis, item.SpecialRelationBasis, item.DateFrom, item.DateTo, item.DeclarationNoFamilyMembers, item.ConnectedWithBank, item.SpecialRelationshipWithBank, item.SpecialContract, item.MalusClawback, item.IsIdentifiedStaff, item.RelatedToPersonJmbg, item.RelatedToPersonPassport, item.RelatedToPersonFbaId, item.StatusLabel, item.CreatedBy, item.CreatedAt, item.ModifiedBy, item.ModifiedAt, item.SpecialRelationBasisDescription, item.RelatedToPersonName, item.RelationBasisDescription, item.VerifiedBy, item.VerifiedAt])),
            includeTitle: true);
        return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"fizicka-lica-{DateTime.UtcNow:yyyyMMdd-HHmm}.xlsx");
    }

    // ─── RelatedPerson — CREATE / UPDATE / DELETE ───────────────────────────

    /// <summary>
    /// Kreira novo povezano fizičko lice. Novi zapis se uvijek čuva u statusu Draft.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsCreate)]
    [ProducesResponseType(typeof(RelatedPersonResponseDTO), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<RelatedPersonResponseDTO>> Create([FromBody] CreateRelatedPersonDTO dto)
    {
        var korisnik = GetKorisnik();
        var result = await _relatedPersonService.Create(dto, korisnik);

        if (result.IsSuccessful)
        {
            return Created($"{Request.Path}/{result.Value.Id}", result.Value);
        }

        return HTTPExceptiontFromResult(result);
    }

    /// <summary>Ažurira postojeće povezano fizičko lice.</summary>
    [HttpPut("{id:long}")]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsEdit)]
    [ProducesResponseType(typeof(RelatedPersonResponseDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<RelatedPersonResponseDTO>> Update([FromRoute] long id, [FromBody] UpdateRelatedPersonDTO dto)
    {
        var korisnik = GetKorisnik();
        var result = await _relatedPersonService.Update(id, dto, korisnik);

        if (result.IsSuccessful)
        {
        }

        return HandleResult(result);
    }

    /// <summary>Soft-delete povezanog fizičkog lica (i svih njegovih aktivnih članova porodice).</summary>
    [HttpDelete("{id:long}")]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsDelete)]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> Delete([FromRoute] long id)
    {
        var korisnik = GetKorisnik();
        var result = await _relatedPersonService.Delete(id, korisnik);

        if (result.IsSuccessful)
        {
            return Ok(new { message = BackendMessages.Message("messages.registry.person.deleted") });
        }

        return HTTPExceptiontFromResult(result).Result!;
    }

    // ─── FamilyMember — READ ─────────────────────────────────────────────────

    /// <summary>Vraća sve aktivne članove porodice za sva matična lica — koristi se za export.</summary>
    [HttpGet("all-family-members")]
    [ProducesResponseType(typeof(List<FamilyMemberResponseDTO>), StatusCodes.Status200OK)]
    public async Task<ActionResult<List<FamilyMemberResponseDTO>>> GetAllFamilyMembers()
    {
        var result = await _relatedPersonService.GetAllFamilyMembers();
        return HandleResult(result);
    }

    /// <summary>Vraća ravnu listu članova porodice za dato matično lice.</summary>
    [HttpGet("{id:long}/family-members")]
    [ProducesResponseType(typeof(List<FamilyMemberResponseDTO>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<FamilyMemberResponseDTO>>> GetFamilyMembers([FromRoute] long id)
    {
        var result = await _relatedPersonService.GetFamilyMembers(id);
        return HandleResult(result);
    }

    /// <summary>
    /// Vraća porodično stablo za dato matično lice — članovi porodice organizovani
    /// hijerarhijski (korijenski čvorovi sa rekurzivno popunjenim Children).
    /// </summary>
    [HttpGet("{id:long}/family-tree")]
    [ProducesResponseType(typeof(List<FamilyMemberResponseDTO>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<List<FamilyMemberResponseDTO>>> GetFamilyTree([FromRoute] long id)
    {
        var result = await _relatedPersonService.GetFamilyTree(id);
        return HandleResult(result);
    }

    // ─── FamilyMember — CREATE / UPDATE / DELETE ────────────────────────────

    /// <summary>
    /// Dodaje novog člana porodice matičnom licu.
    /// Vraća HTTP 400 ako matično lice ima postavljenu izjavu o nepostojanju članova porodice.
    /// </summary>
    [HttpPost("{id:long}/family-members")]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsCreate)]
    [ProducesResponseType(typeof(FamilyMemberResponseDTO), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FamilyMemberResponseDTO>> AddFamilyMember([FromRoute] long id, [FromBody] CreateFamilyMemberDTO dto)
    {
        var korisnik = GetKorisnik();
        var result = await _relatedPersonService.AddFamilyMember(id, dto, korisnik);

        if (result.IsSuccessful)
        {
            return Created($"{Request.Path}/{result.Value.Id}", result.Value);
        }

        return HTTPExceptiontFromResult(result);
    }

    /// <summary>Ažurira podatke postojećeg člana porodice.</summary>
    [HttpPut("{id:long}/family-members/{familyMemberId:long}")]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsEdit)]
    [ProducesResponseType(typeof(FamilyMemberResponseDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<FamilyMemberResponseDTO>> UpdateFamilyMember(
        [FromRoute] long id,
        [FromRoute] long familyMemberId,
        [FromBody] UpdateFamilyMemberDTO dto)
    {
        var korisnik = GetKorisnik();
        var result = await _relatedPersonService.UpdateFamilyMember(id, familyMemberId, dto, korisnik);

        if (result.IsSuccessful)
        {
        }

        return HandleResult(result);
    }

    /// <summary>Soft-delete člana porodice.</summary>
    [HttpDelete("{id:long}/family-members/{familyMemberId:long}")]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsDelete)]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<ActionResult> DeleteFamilyMember([FromRoute] long id, [FromRoute] long familyMemberId)
    {
        var korisnik = GetKorisnik();
        var result = await _relatedPersonService.DeleteFamilyMember(id, familyMemberId, korisnik);

        if (result.IsSuccessful)
        {
            return Ok(new { message = BackendMessages.Message("messages.registry.family.deleted") });
        }

        return HTTPExceptiontFromResult(result).Result!;
    }

    // ─── Import ───────────────────────────────────────────────────────────────

    [HttpGet("import/template")]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsCreate)]
    public IActionResult DownloadImportTemplate() => File(
        BL.Services.RelatedPersonService.CreateImportTemplate(), RegistryExcelExporter.WorkbookContentType, "predlozak-fizicka-lica.xlsx");

    /// <summary>Uvozi evidenciju lica iz Excel predloška ili podržanog exporta.</summary>
    [HttpPost("import")]
    [Authorize(Policy = ApplicationPolicies.PhysicalPersonsCreate)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ImportResultDTO), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Import(IFormFile file)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { message = BackendMessages.Message("errors.workbook.required") });

        if (!file.FileName.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
            return BadRequest(new { message = BackendMessages.Message("errors.workbook.format") });
        if (file.Length > 10 * 1024 * 1024)
            return BadRequest(new { message = BackendMessages.Message("errors.workbook.size") });

        using var stream = file.OpenReadStream();
        var korisnik = GetKorisnik();
        var result = await _relatedPersonService.ImportFromExcelAsync(stream, korisnik);

        return Ok(result);
    }

    // ─── Helper ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Uses the authenticated email claim; no fabricated actor fallback.
    /// </summary>
    private string GetKorisnik()
    {
        return RBBH.ConnectedParties.Helpers.AuthenticatedActor.Username(User);
    }
}
