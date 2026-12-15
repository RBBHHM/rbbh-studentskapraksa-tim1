using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO;
using RBBH.ConnectedParties.DL.DTO.RelatedPersons;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions.Validations;
using RBBH.ConnectedParties.Helpers.Validators;
using RBBH.ConnectedParties.Helpers.Excel;
using RBBH.ConnectedParties.Helpers.Policies;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace RBBH.ConnectedParties.BL.Services;

/// <summary>
/// Implementacija servisa za evidenciju povezanih fizičkih lica i članova porodice.
/// </summary>
public class RelatedPersonService(
    ConnectedPartiesDbContext dbContext,
    IEmailService emailService,
    IOptions<EmailSettings> emailSettings,
    IHttpContextAccessor? actor = null) : IRelatedPersonService
{
    private static readonly ExcelImportSchema.Column[] ImportColumns =
    [
        new("Ime / First name", "Ime", "First name"),
        new("Prezime / Last name", "Prezime", "Last name"),
        new("Rezidentnost / Residency", "Rezidentnost", "Residency"),
        new("JMBG / National ID", "JMBG", "National ID"),
        new("Broj pasoša / Passport number", "Broj pasoša", "Passport number"),
        new("FBA ID", "FBA ID"),
        new("Osnov povezanosti / Relation basis", "Osnov povezanosti", "Relation basis"),
        new("Osnov posebnog odnosa / Special relationship basis", "Osnov posebnog odnosa", "Special relationship basis"),
        new("Datum od / Date from", "Datum od", "Date from"),
        new("Datum do / Date to", "Datum do", "Date to"),
        new("Izjava bez članova porodice / No family members", "Izjava bez članova porodice", "Izjava o nepostojanju članova porodice", "No family members"),
        new("Povezano lice s Bankom / Related to the Bank", "Pov. lice sa Bankom", "Povezano lice s Bankom", "Related to the Bank"),
        new("Poseban odnos s Bankom / Special relationship with the Bank", "Lice u posebnom odnosu sa Bankom", "Poseban odnos s Bankom", "Special relationship with the Bank"),
        new("Poseban ugovor / Special contract", "Poseban ugovor", "Special contract"),
        new("Malus & Clawback", "Malus & Clawback")
    ];
    private static readonly ExcelImportSchema.Column[] V2Columns =
    [
        .. ImportColumns,
        new("Opis povezanosti", "Opis povezanosti", "Relation description"), new("Identifikovani zaposlenik", "Identifikovani zaposlenik", "Identified staff"),
        new("JMBG povezanog lica", "JMBG povezanog lica", "Related person JMBG"),
        new("Pasoš povezanog lica", "Pasoš povezanog lica", "Related person passport"),
        new("FBA ID povezanog lica", "FBA ID povezanog lica", "Related person FBA ID"),
        new("Status", "Status"), new("Kreirao", "Kreirao", "Created by"), new("Kreirano", "Kreirano", "Created at"),
        new("Izmijenio", "Izmijenio", "Modified by"), new("Izmijenjeno", "Izmijenjeno", "Modified at")
    ];
    private static readonly ExcelImportSchema.Column[] V3Columns =
    [
        .. V2Columns,
        new("Opis osnova posebnog odnosa", "Opis osnova posebnog odnosa", "Special relationship basis description")
    ];
    private static readonly ExcelImportSchema.Column[] V4Columns =
    [
        .. V3Columns,
        new("Ime i prezime povezanog lica", "Ime i prezime povezanog lica", "Related person's full name"),
        new("Opis zakona za osnov povezanosti", "Opis zakona za osnov povezanosti", "Relationship basis legal description")
    ];
    private const string FamilyMembersHeader = "Članovi porodice";
    private static readonly ExcelImportSchema.Column[] TemplateColumns =
    [
        .. ImportColumns.Take(10),
        new(FamilyMembersHeader, FamilyMembersHeader, "Family members", "Familienangehörige"),
        .. ImportColumns.Skip(11),
        .. V2Columns.Skip(16).Take(4)
    ];

    internal static byte[] CreateImportTemplate(IReadOnlyDictionary<string, IReadOnlyList<string>> dropdowns) => RegistryExcelExporter.CreateTemplate(
        RegistryExcelExporter.PhysicalTitle, TemplateColumns.Select(column => column.AcceptedHeaders[0]).ToArray(), dropdowns,
        4, 5, 6, 17, 18, 19);

    private readonly ConnectedPartiesDbContext _dbContext = dbContext;
    private readonly IEmailService _emailService = emailService;
    private readonly EmailSettings _emailSettings = emailSettings.Value;

    // ─── RelatedPerson — READ ───────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<List<RelatedPersonSummaryDTO>>> GetAll()
    {
        var items = await _dbContext.RelatedPersons
            .AsNoTracking()
            .Where(rp => rp.IsActive)
            .OrderByDescending(rp => rp.CreatedAt).ThenBy(rp => rp.Id)
            .ProjectToType<RelatedPersonSummaryDTO>()
            .ToListAsync();

        return Result<List<RelatedPersonSummaryDTO>>.Success(items);
    }

    public async Task<ReferencePage<RelatedPersonSummaryDTO>> Page(string? search, int page, int pageSize, CancellationToken ct, bool expiringSoon = false, bool expired = false)
    {
        if (search?.Length > 200) throw new RBBH.ConnectedParties.Exceptions.BusinessRuleException(400, "registry.invalid_search");
        page = Math.Clamp(page, 1, 1_000_000); pageSize = Math.Clamp(pageSize, 1, 100);
        var query = _dbContext.RelatedPersons.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(row => (row.FirstName + " " + row.LastName).ToUpper().Contains(term) ||
                (row.JMBG != null && row.JMBG.Contains(term)) ||
                (row.PassportNumber != null && row.PassportNumber.ToUpper().Contains(term)) ||
                (row.FBAId != null && row.FBAId.ToUpper().Contains(term)) ||
                (row.RelationBasis != null && row.RelationBasis.ToUpper().Contains(term)) ||
                (row.SpecialRelationBasis != null && row.SpecialRelationBasis.ToUpper().Contains(term)) ||
                row.CreatedBy.ToUpper().Contains(term) ||
                (row.ModifiedBy != null && row.ModifiedBy.ToUpper().Contains(term)) ||
                (row.VerifiedBy != null && row.VerifiedBy.ToUpper().Contains(term)));
        }
        var today = DateTime.UtcNow.Date;
        if (expired)
            query = query.Where(row => row.DateTo < today);
        else if (expiringSoon)
        {
            var endExclusive = today.AddDays(15);
            query = query.Where(row => row.DateTo >= today && row.DateTo < endExclusive);
        }

        var ordered = expired
            ? query.OrderByDescending(row => row.DateTo).ThenBy(row => row.LastName)
            : expiringSoon
                ? query.OrderBy(row => row.DateTo).ThenBy(row => row.LastName)
                : query.OrderBy(row => row.LastName);
        var items = await ordered.ThenBy(row => row.FirstName).ThenBy(row => row.Id)
            .Skip((page - 1) * pageSize).Take(pageSize).ProjectToType<RelatedPersonSummaryDTO>().ToListAsync(ct);
        var total = page == 1 && items.Count < pageSize ? items.Count : await query.CountAsync(ct);
        return new(items, total, page, pageSize);
    }

    public async Task<Result<List<RelatedPersonResponseDTO>>> ExportData(CancellationToken ct)
    {
        var items = await _dbContext.RelatedPersons.AsNoTracking().OrderBy(row => row.LastName).ThenBy(row => row.FirstName).ThenBy(row => row.Id)
            .Take(5001).ProjectToType<RelatedPersonResponseDTO>().ToListAsync(ct);
        if (items.Count > 5000)
            return Result<List<RelatedPersonResponseDTO>>.ValidationError(BackendMessages.Message("errors.workbook.export.limit"));

        var basis = await ExportDescriptions("OSNOV_POVEZANOSTI", items.Select(item => item.RelationBasis), false, ct);
        var special = await ExportDescriptions("OSNOV_POSEBNOG_ODNOSA", items.Select(item => item.SpecialRelationBasis), true, ct);
        foreach (var item in items)
        {
            if (item.RelationBasis is { } code)
                item.RelationBasisDescription = basis.GetValueOrDefault(code.Trim());
            if (item.SpecialRelationBasis is { } specialCode)
                item.SpecialRelationBasisDescription = special.GetValueOrDefault(specialCode.Trim());
        }
        return Result<List<RelatedPersonResponseDTO>>.Success(items);
    }

    private async Task<Dictionary<string, string?>> ExportDescriptions(string category, IEnumerable<string?> keys,
        bool useNameIfMissing, CancellationToken ct)
    {
        var codes = keys.Where(code => !string.IsNullOrWhiteSpace(code)).Select(code => code!.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        if (codes.Length == 0) return result;

        var rows = await _dbContext.CodeLists.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.Definition!.Name == category && (codes.Contains(row.Kod) || codes.Contains(row.Naziv)))
            .OrderByDescending(row => row.Aktivan).ThenBy(row => row.ID)
            .Select(row => new { row.Kod, row.Naziv, row.Opis }).ToListAsync(ct);
        foreach (var row in rows)
            if (!string.IsNullOrWhiteSpace(row.Kod)) result.TryAdd(row.Kod, Description(row.Opis, row.Naziv));
        foreach (var row in rows)
            if (!string.IsNullOrWhiteSpace(row.Naziv)) result.TryAdd(row.Naziv, Description(row.Opis, row.Naziv));
        return result;

        string? Description(string? description, string name) =>
            !string.IsNullOrWhiteSpace(description) ? description : useNameIfMissing ? name : null;
    }

    /// <inheritdoc/>
    public async Task<Result<List<RelatedPersonResponseDTO>>> GetAllDetailed()
    {
        var items = await _dbContext.RelatedPersons
            .AsNoTracking()
            .Where(rp => rp.IsActive)
            .OrderByDescending(rp => rp.CreatedAt).ThenBy(rp => rp.Id)
            .ProjectToType<RelatedPersonResponseDTO>()
            .ToListAsync();

        return Result<List<RelatedPersonResponseDTO>>.Success(items);
    }

    /// <inheritdoc/>
    public async Task<Result<RelatedPersonResponseDTO>> GetById(long id)
    {
        if (id == 0)
            return Result<RelatedPersonResponseDTO>.ValidationError(BackendMessages.Message("validation.identifier.invalid"));

        var entity = await _dbContext.RelatedPersons
            .AsNoTracking()
            .Include(rp => rp.RelatedToPerson)
            .FirstOrDefaultAsync(rp => rp.Id == id && rp.IsActive);

        if (entity is null)
            return Result<RelatedPersonResponseDTO>.NotFoundError(BackendMessages.Message("validation.person.id.missing", id));

        return Result<RelatedPersonResponseDTO>.Success(entity.Adapt<RelatedPersonResponseDTO>());
    }

    public async Task<Result<List<RelatedPersonTreeNodeDTO>>> GetRelationshipTree(long relatedPersonId)
    {
        var ct = actor?.HttpContext?.RequestAborted ?? default;
        var people = _dbContext.RelatedPersons.AsNoTracking().Where(person => person.IsActive);
        IQueryable<RelationshipPerson> Project(IQueryable<RelatedPerson> query) =>
            query.Select(person => new RelationshipPerson(person.Id, person.RelatedToPersonId, person.FirstName,
                person.LastName, person.IsIdentifiedStaff));
        var root = await Project(people.Where(person => person.Id == relatedPersonId)).SingleOrDefaultAsync(ct);
        if (root is null)
            return Result<List<RelatedPersonTreeNodeDTO>>.NotFoundError(BackendMessages.Message("validation.person.missing"));

        var visited = new HashSet<long>();
        while (root.RelatedToPersonId is { } parentId && visited.Add(root.Id))
        {
            var parent = await Project(people.Where(person => person.Id == parentId)).SingleOrDefaultAsync(ct);
            if (parent is null) break;
            root = parent;
        }

        var descendants = new List<RelationshipPerson>();
        visited.Clear();
        visited.Add(root.Id);
        long[] parentIds = [root.Id];
        while (parentIds.Length > 0)
        {
            var children = await Project(people.Where(person =>
                    person.RelatedToPersonId.HasValue && parentIds.Contains(person.RelatedToPersonId.Value))
                .OrderBy(person => person.FirstName).ThenBy(person => person.LastName).ThenBy(person => person.Id))
                .ToListAsync(ct);
            descendants.AddRange(children);
            parentIds = children.Where(person => visited.Add(person.Id)).Select(person => person.Id).ToArray();
        }
        var childrenByParent = descendants.ToLookup(person => person.RelatedToPersonId);

        RelatedPersonTreeNodeDTO Build(RelationshipPerson person, HashSet<long> path)
        {
            var node = new RelatedPersonTreeNodeDTO
            {
                Id = person.Id,
                FirstName = person.FirstName,
                LastName = person.LastName,
                PersonType = person.RelatedToPersonId.HasValue ? "FamilyMember" : person.IsIdentifiedStaff ? "Employee" : "RelatedPerson",
                PersonTypeLabel = person.RelatedToPersonId.HasValue ? BackendMessages.Message("labels.person.type.family") : person.IsIdentifiedStaff ? BackendMessages.Message("labels.person.type.employee") : BackendMessages.Message("labels.person.type.related")
            };

            if (!path.Add(person.Id)) return node;
            node.Children = childrenByParent[person.Id]
                .Select(candidate => Build(candidate, path))
                .ToList();
            path.Remove(person.Id);
            return node;
        }

        return Result<List<RelatedPersonTreeNodeDTO>>.Success([Build(root, [])]);
    }

    private sealed record RelationshipPerson(long Id, long? RelatedToPersonId, string FirstName, string LastName, bool IsIdentifiedStaff);

    public async Task<DuplicateIdentityResponseDTO> CheckDuplicateIdentity(
        string? jmbg,
        string? passportNumber,
        string? fbaId,
        long? excludeId = null)
    {
        var normalizedJmbg = NormalizeIdentifier(jmbg);
        var normalizedPassport = NormalizeIdentifier(passportNumber)?.ToUpperInvariant();
        var normalizedFba = NormalizeIdentifier(fbaId)?.ToUpperInvariant();
        var query = _dbContext.RelatedPersons.AsNoTracking().Where(person => !excludeId.HasValue || person.Id != excludeId.Value);

        if (normalizedJmbg is not null && await query.AnyAsync(person => person.JMBG == normalizedJmbg))
            return Duplicate("jmbg", BackendMessages.Message("validation.person.identity.jmbg.duplicate"));
        if (normalizedPassport is not null && await query.AnyAsync(person => person.PassportNumber != null && person.PassportNumber.ToUpper() == normalizedPassport))
            return Duplicate("passportNumber", BackendMessages.Message("validation.person.identity.passport.duplicate"));
        if (normalizedFba is not null && await query.AnyAsync(person => person.FBAId != null && person.FBAId.ToUpper() == normalizedFba))
            return Duplicate("fbaId", BackendMessages.Message("validation.person.identity.fba.duplicate"));
        return new DuplicateIdentityResponseDTO();
    }

    private static DuplicateIdentityResponseDTO Duplicate(string field, string message) =>
        new() { Exists = true, Field = field, Message = message };

    private static string? NormalizeIdentifier(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    // ─── RelatedPerson — CREATE / UPDATE / DELETE ───────────────────────────

    /// <inheritdoc/>
    public async Task<Result<RelatedPersonResponseDTO>> Create(CreateRelatedPersonDTO dto, string korisnik)
    {
        var invalidLink = ValidateLocalFamilyLink(dto.SpecialRelationBasis, dto.RelatedToPersonId, null);
        if (invalidLink is not null)
            return Result<RelatedPersonResponseDTO>.ValidationError(invalidLink);

        ImmediateFamilyPolicy.Apply(dto);
        var validationError = RelatedPersonValidator.Validate(dto);
        if (validationError is not null)
            return Result<RelatedPersonResponseDTO>.ValidationError(validationError);

        var choices = await Helpers.CodebookChoices.Load(_dbContext, actor?.HttpContext?.RequestAborted ?? default, "OSNOV_POVEZANOSTI", "OSNOV_POSEBNOG_ODNOSA");
        choices.Check("OSNOV_POVEZANOSTI", dto.RelationBasis, "relationBasis");
        choices.Check("OSNOV_POSEBNOG_ODNOSA", dto.SpecialRelationBasis, "specialRelationBasis");
        var duplicate = await CheckDuplicateIdentity(dto.JMBG, dto.PassportNumber, dto.FBAId);
        if (duplicate.Exists)
            return Result<RelatedPersonResponseDTO>.ValidationError(duplicate.Message!);

        var linkError = await ValidateFamilyLink(dto.RelatedToPersonId, null);
        if (linkError is not null)
            return Result<RelatedPersonResponseDTO>.ValidationError(linkError);

        var entity = dto.Adapt<RelatedPerson>();
        entity.Status = RelatedPersonStatus.Draft;
        entity.IsActive = true;
        entity.CreatedAt = DateTime.UtcNow;
        entity.CreatedBy = korisnik;

        // Normalizacija JMBG-a (uklanjanje praznina)
        if (!string.IsNullOrWhiteSpace(entity.JMBG))
            entity.JMBG = entity.JMBG.Trim();

        entity.PassportNumber = NormalizeIdentifier(entity.PassportNumber)?.ToUpperInvariant();
        entity.FBAId = NormalizeIdentifier(entity.FBAId);
        _dbContext.RelatedPersons.Add(entity);
        await new HrRelationshipNotices(_dbContext).StageNewAsync(actor?.HttpContext?.RequestAborted ?? default);
        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "INSERT", korisnik, actor,
            newValues: entity.Adapt<RelatedPersonResponseDTO>()));
        await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);


        return Result<RelatedPersonResponseDTO>.Success(entity.Adapt<RelatedPersonResponseDTO>());
    }

    /// <inheritdoc/>
    public async Task<Result<RelatedPersonResponseDTO>> Update(long id, UpdateRelatedPersonDTO dto, string korisnik)
    {
        if (id == 0)
            return Result<RelatedPersonResponseDTO>.ValidationError(BackendMessages.Message("validation.identifier.invalid"));

        var invalidLink = ValidateLocalFamilyLink(dto.SpecialRelationBasis, dto.RelatedToPersonId, id);
        if (invalidLink is not null)
            return Result<RelatedPersonResponseDTO>.ValidationError(invalidLink);

        ImmediateFamilyPolicy.Apply(dto);
        var validationError = RelatedPersonValidator.Validate(dto);
        if (validationError is not null)
            return Result<RelatedPersonResponseDTO>.ValidationError(validationError);

        var choices = await Helpers.CodebookChoices.Load(_dbContext, actor?.HttpContext?.RequestAborted ?? default, "OSNOV_POVEZANOSTI", "OSNOV_POSEBNOG_ODNOSA");
        choices.Check("OSNOV_POVEZANOSTI", dto.RelationBasis, "relationBasis");
        choices.Check("OSNOV_POSEBNOG_ODNOSA", dto.SpecialRelationBasis, "specialRelationBasis");
        var duplicate = await CheckDuplicateIdentity(dto.JMBG, dto.PassportNumber, dto.FBAId, id);
        if (duplicate.Exists)
            return Result<RelatedPersonResponseDTO>.ValidationError(duplicate.Message!);

        var linkError = await ValidateFamilyLink(dto.RelatedToPersonId, id);
        if (linkError is not null)
            return Result<RelatedPersonResponseDTO>.ValidationError(linkError);

        var entity = await _dbContext.RelatedPersons
            .AsTracking()
            .FirstOrDefaultAsync(rp => rp.Id == id);

        if (entity is null)
            return Result<RelatedPersonResponseDTO>.NotFoundError(BackendMessages.Message("validation.person.id.missing", id));

        var before = entity.Adapt<RelatedPersonResponseDTO>();
        dto.Adapt(entity);
        entity.JMBG = NormalizeIdentifier(entity.JMBG);
        entity.PassportNumber = NormalizeIdentifier(entity.PassportNumber)?.ToUpperInvariant();
        entity.FBAId = NormalizeIdentifier(entity.FBAId);
        entity.MarkModified(DateTime.UtcNow);
        entity.ModifiedBy = korisnik;

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "UPDATE", korisnik, actor,
            oldValues: before, newValues: entity.Adapt<RelatedPersonResponseDTO>()));
        await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);


        return Result<RelatedPersonResponseDTO>.Success(entity.Adapt<RelatedPersonResponseDTO>());
    }

    /// <inheritdoc/>
    public async Task<Result<bool>> Delete(long id, string korisnik)
    {
        if (id == 0)
            return Result<bool>.ValidationError(BackendMessages.Message("validation.identifier.invalid"));

        var entity = await _dbContext.RelatedPersons
            .IgnoreQueryFilters()
            .Include(rp => rp.RelatedFamilyMembers)
            .Include(rp => rp.FamilyMembers)
            .AsTracking()
            .FirstOrDefaultAsync(rp => rp.Id == id);

        if (entity is null)
            return Result<bool>.NotFoundError(BackendMessages.Message("validation.person.id.missing", id));

        var now = DateTime.UtcNow;

        // Never discard family records implicitly, including inactive history.
        if (entity.FamilyMembers.Count != 0)
            return Result<bool>.ValidationError(BackendMessages.Message("validation.family.children.delete"));

        // An active immediate-family record must retain its mandatory connection.
        if (entity.RelatedFamilyMembers.Any(member => member.IsActive &&
            RelatedPersonValidator.IsImmediateFamily(member.SpecialRelationBasis)))
            return Result<bool>.ValidationError(BackendMessages.Message("validation.person.family.link.required"));

        var before = entity.Adapt<RelatedPersonResponseDTO>();

        // Povezana lica ostaju u registru; uklanja se samo veza prema obrisanom licu.
        foreach (var member in entity.RelatedFamilyMembers)
        {
            _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "UPDATE", korisnik, actor,
                oldValues: new { relatedToPersonId = entity.Id }, newValues: new { relatedToPersonId = (long?)null }));
            member.RelatedToPersonId = null;
            member.MarkModified(now);
            member.ModifiedBy = korisnik;
        }

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "DELETE", korisnik, actor,
            oldValues: before));
        _dbContext.RelatedPersons.Remove(entity);
        await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);

        return Result<bool>.Success(true);
    }

    /// <inheritdoc/>
    public async Task<Result<RelatedPersonResponseDTO>> Verify(long id, string korisnik)
    {
        if (id == 0)
            return Result<RelatedPersonResponseDTO>.ValidationError(BackendMessages.Message("validation.identifier.invalid"));

        var entity = await _dbContext.RelatedPersons
            .AsTracking()
            .FirstOrDefaultAsync(rp => rp.Id == id && rp.IsActive);

        if (entity is null)
            return Result<RelatedPersonResponseDTO>.NotFoundError(BackendMessages.Message("validation.person.id.missing", id));

        if (entity.Status == RelatedPersonStatus.Verified)
            return Result<RelatedPersonResponseDTO>.ValidationError(BackendMessages.Message("validation.person.verified"));

        if (Helpers.RegistryVerification.IsOwnRecord(entity.CreatedBy, korisnik, actor))
            return Result<RelatedPersonResponseDTO>.ValidationError(BackendMessages.Message("errors.verification.self.denied"),
                code: Helpers.RegistryVerification.SelfDenied);

        await Helpers.RegistryVerification.RequireSharedRoleAsync(_dbContext, entity.CreatedBy, actor,
            RBBH.ConnectedParties.Helpers.Constants.ApplicationAccessRoles.PhysicalPersons,
            RBBH.ConnectedParties.Helpers.Constants.ApplicationPermissions.PhysicalPersonsEdit);

        var before = new { status = entity.Status.ToString(), verifiedBy = entity.VerifiedBy, verifiedAt = entity.VerifiedAt };
        entity.Status = RelatedPersonStatus.Verified;
        entity.VerifiedBy = korisnik;
        entity.VerifiedAt = DateTime.UtcNow;
        entity.ModifiedBy = korisnik;
        entity.MarkModified(DateTime.UtcNow);

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "VERIFY", korisnik, actor,
            before, new { status = entity.Status.ToString(), verifiedBy = entity.VerifiedBy, verifiedAt = entity.VerifiedAt }));
        await _dbContext.SaveChangesAsync();

        return Result<RelatedPersonResponseDTO>.Success(entity.Adapt<RelatedPersonResponseDTO>());
    }

    private static string? ValidateLocalFamilyLink(string? basis, long? parentId, long? personId)
    {
        if (parentId is null) return null;
        if (!RelatedPersonValidator.IsImmediateFamily(basis))
            return BackendMessages.Message("validation.person.link.forbidden");
        if (parentId == personId)
            return BackendMessages.Message("validation.person.link.self");
        if (parentId <= 0)
            return BackendMessages.Message("validation.identifier.invalid");
        return null;
    }

    private async Task<string?> ValidateFamilyLink(long? relatedToPersonId, long? currentPersonId)
    {
        if (!relatedToPersonId.HasValue)
            return null;
        var exists = await _dbContext.RelatedPersons
            .AsNoTracking()
            .AnyAsync(person => person.Id == relatedToPersonId.Value && person.IsActive);
        if (!exists)
            return BackendMessages.Message("validation.person.link.missing");

        if (currentPersonId.HasValue && await CreatesRelatedPersonCycle(currentPersonId.Value, relatedToPersonId.Value))
            return BackendMessages.Message("validation.person.link.cycle");

        return null;
    }

    private async Task<bool> CreatesRelatedPersonCycle(long currentPersonId, long candidateParentId)
    {
        var visited = new HashSet<long>();
        long? cursor = candidateParentId;
        while (cursor.HasValue && visited.Add(cursor.Value))
        {
            if (cursor.Value == currentPersonId)
                return true;

            cursor = await _dbContext.RelatedPersons
                .AsNoTracking()
                .Where(person => person.Id == cursor.Value && person.IsActive)
                .Select(person => person.RelatedToPersonId)
                .SingleOrDefaultAsync();
        }

        return false;
    }

    // ─── FamilyMember — READ ─────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<List<FamilyMemberResponseDTO>>> GetAllFamilyMembers()
    {
        var members = await _dbContext.FamilyMembers
            .AsNoTracking()
            .Where(fm => fm.IsActive)
            .OrderBy(fm => fm.RelatedPersonId)
            .ThenBy(fm => fm.CreatedAt)
            .ToListAsync();

        return Result<List<FamilyMemberResponseDTO>>.Success(
            members.Adapt<List<FamilyMemberResponseDTO>>());
    }

    /// <inheritdoc/>
    public async Task<Result<List<FamilyMemberResponseDTO>>> GetFamilyMembers(long relatedPersonId)
    {
        var personExists = await RelatedPersonExists(relatedPersonId);
        if (!personExists)
            return Result<List<FamilyMemberResponseDTO>>.NotFoundError(
                BackendMessages.Message("validation.person.id.missing", relatedPersonId));

        var members = await _dbContext.FamilyMembers
            .AsNoTracking()
            .Where(fm => fm.RelatedPersonId == relatedPersonId)
            .OrderBy(fm => fm.CreatedAt)
            .ToListAsync();

        return Result<List<FamilyMemberResponseDTO>>.Success(
            members.Adapt<List<FamilyMemberResponseDTO>>());
    }

    /// <inheritdoc/>
    public async Task<Result<List<FamilyMemberResponseDTO>>> GetFamilyTree(long relatedPersonId)
    {
        var personExists = await RelatedPersonExists(relatedPersonId);
        if (!personExists)
            return Result<List<FamilyMemberResponseDTO>>.NotFoundError(
                BackendMessages.Message("validation.person.id.missing", relatedPersonId));

        var members = await _dbContext.FamilyMembers
            .AsNoTracking()
            .Where(fm => fm.RelatedPersonId == relatedPersonId)
            .OrderBy(fm => fm.CreatedAt)
            .ToListAsync();

        var dtos = members.Adapt<List<FamilyMemberResponseDTO>>();
        var tree = BuildFamilyTree(dtos);

        return Result<List<FamilyMemberResponseDTO>>.Success(tree);
    }

    // ─── FamilyMember — CREATE / UPDATE / DELETE ────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<FamilyMemberResponseDTO>> AddFamilyMember(long relatedPersonId, CreateFamilyMemberDTO dto, string korisnik)
    {
        var validationError = RelatedPersonValidator.Validate(dto);
        if (validationError is not null)
            return Result<FamilyMemberResponseDTO>.ValidationError(validationError);

        var relatedPerson = await _dbContext.RelatedPersons
            .Include(rp => rp.FamilyMembers)
            .FirstOrDefaultAsync(rp => rp.Id == relatedPersonId);

        if (relatedPerson is null)
            return Result<FamilyMemberResponseDTO>.NotFoundError(
                BackendMessages.Message("validation.person.id.missing", relatedPersonId));

        var declarationError = RelatedPersonValidator.ValidateCanAddFamilyMember(relatedPerson);
        if (declarationError is not null)
            return Result<FamilyMemberResponseDTO>.ValidationError(declarationError);

        // Ako je naveden ParentFamilyMemberId, mora pripadati istom matičnom licu
        if (dto.ParentFamilyMemberId.HasValue)
        {
            var parentExists = relatedPerson.FamilyMembers
                .Any(fm => fm.Id == dto.ParentFamilyMemberId.Value && fm.IsActive);

            if (!parentExists)
                return Result<FamilyMemberResponseDTO>.ValidationError(
                    BackendMessages.Message("validation.family.parent.missing"));
        }

        var entity = dto.Adapt<FamilyMember>();
        entity.RelatedPersonId = relatedPersonId;
        entity.IsActive = true;
        entity.CreatedAt = DateTime.UtcNow;
        entity.CreatedBy = korisnik;

        if (!string.IsNullOrWhiteSpace(entity.JMBG))
            entity.JMBG = entity.JMBG.Trim();

        _dbContext.FamilyMembers.Add(entity);
        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("FamilyMember", "INSERT", korisnik, actor,
            newValues: entity.Adapt<FamilyMemberResponseDTO>()));
        await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);

        return Result<FamilyMemberResponseDTO>.Success(entity.Adapt<FamilyMemberResponseDTO>());
    }

    /// <inheritdoc/>
    public async Task<Result<FamilyMemberResponseDTO>> UpdateFamilyMember(long relatedPersonId, long familyMemberId, UpdateFamilyMemberDTO dto, string korisnik)
    {
        var validationError = RelatedPersonValidator.Validate(dto);
        if (validationError is not null)
            return Result<FamilyMemberResponseDTO>.ValidationError(validationError);

        var entity = await _dbContext.FamilyMembers
            .AsTracking()
            .FirstOrDefaultAsync(fm => fm.Id == familyMemberId && fm.RelatedPersonId == relatedPersonId);

        if (entity is null)
            return Result<FamilyMemberResponseDTO>.NotFoundError(
                BackendMessages.Message("validation.family.id.missing", familyMemberId, relatedPersonId));

        // Validacija ParentFamilyMemberId: ne smije pokazivati na samog sebe niti
        // kreirati ciklus, i mora pripadati istom matičnom licu.
        if (dto.ParentFamilyMemberId.HasValue)
        {
            if (dto.ParentFamilyMemberId.Value == entity.Id)
                return Result<FamilyMemberResponseDTO>.ValidationError(
                    BackendMessages.Message("validation.family.parent.self"));

            var parentExists = await _dbContext.FamilyMembers
                .AnyAsync(fm => fm.Id == dto.ParentFamilyMemberId.Value
                                && fm.RelatedPersonId == relatedPersonId
                                && fm.IsActive);

            if (!parentExists)
                return Result<FamilyMemberResponseDTO>.ValidationError(
                    BackendMessages.Message("validation.family.parent.missing"));

            var wouldCreateCycle = await CreatesCycle(entity.Id, dto.ParentFamilyMemberId.Value);
            if (wouldCreateCycle)
                return Result<FamilyMemberResponseDTO>.ValidationError(
                    BackendMessages.Message("validation.family.cycle"));
        }

        var before = entity.Adapt<FamilyMemberResponseDTO>();
        dto.Adapt(entity);

        if (!string.IsNullOrWhiteSpace(entity.JMBG))
            entity.JMBG = entity.JMBG.Trim();

        entity.ModifiedAt = DateTime.UtcNow;
        entity.ModifiedBy = korisnik;

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("FamilyMember", "UPDATE", korisnik, actor,
            oldValues: before, newValues: entity.Adapt<FamilyMemberResponseDTO>()));
        await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);

        return Result<FamilyMemberResponseDTO>.Success(entity.Adapt<FamilyMemberResponseDTO>());
    }

    /// <inheritdoc/>
    public async Task<Result<bool>> DeleteFamilyMember(long relatedPersonId, long familyMemberId, string korisnik)
    {
        var entity = await _dbContext.FamilyMembers
            .IgnoreQueryFilters()
            .Include(fm => fm.ChildFamilyMembers)
            .AsTracking()
            .FirstOrDefaultAsync(fm => fm.Id == familyMemberId && fm.RelatedPersonId == relatedPersonId);

        if (entity is null)
            return Result<bool>.NotFoundError(
                BackendMessages.Message("validation.family.id.missing", familyMemberId, relatedPersonId));

        if (entity.ChildFamilyMembers.Count != 0)
            return Result<bool>.ValidationError(
                BackendMessages.Message("validation.family.children.delete"));

        var before = entity.Adapt<FamilyMemberResponseDTO>();

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("FamilyMember", "DELETE", korisnik, actor,
            oldValues: before));
        _dbContext.FamilyMembers.Remove(entity);
        await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);

        return Result<bool>.Success(true);
    }

    // ─── Import ─────────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<ImportResultDTO> ImportFromExcelAsync(Stream stream, string createdBy)
    {
        using var wb = ExcelImportSchema.OpenWorkbook(stream);
        var ws = wb.Worksheets.First();
        var headerRow = ExcelImportSchema.FindRegistryHeaderRow(ws, RegistryExcelExporter.PhysicalTitle);
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;

        var result = new ImportResultDTO();
        var columnCount = ws.LastColumnUsed()?.ColumnNumber();
        var hasLegacyDescription = columnCount is 25 or 26 or 27 or 28 &&
            !ExcelImportSchema.CellText(ws.Cell(headerRow, 16)).Contains("zaposlenik", StringComparison.OrdinalIgnoreCase) &&
            !ExcelImportSchema.CellText(ws.Cell(headerRow, 16)).Contains("staff", StringComparison.OrdinalIgnoreCase);
        var staffColumn = hasLegacyDescription ? 17 : 16;
        var isV3 = columnCount == V3Columns.Length - (hasLegacyDescription ? 0 : 1);
        var isV4 = columnCount == V4Columns.Length - (hasLegacyDescription ? 0 : 1);
        var isV2 = isV4 || isV3 || columnCount == V2Columns.Length - (hasLegacyDescription ? 0 : 1);
        // Keep earlier exports importable. The appended fields are informational;
        // imports identify linked people and legal bases using the existing identifiers.
        var columns = isV4 ? V4Columns : isV3 ? V3Columns : isV2 ? V2Columns : ImportColumns;
        if (isV2 && !hasLegacyDescription) columns = columns.Where((_, index) => index != 15).ToArray();
        var exportOrder = RegistryExportOrder.PhysicalColumns;
        var isCurrentExport = ws.LastColumnUsed()?.ColumnNumber() == exportOrder.Count;
        if (isCurrentExport)
        {
            columns = RegistryExportOrder.Physical<ExcelImportSchema.Column>([.. V4Columns.Where((_, index) => index != 15),
                new("Verifikovao", "Verifikovao", "Verified by"), new("Verifikovano", "Verifikovano", "Verified at")]);
            isV2 = true;
        }
        if (isCurrentExport) staffColumn = 16;
        int Column(int original) => isCurrentExport ? RegistryExportOrder.Position(exportOrder, original) : original;
        var isTemplate = columnCount == TemplateColumns.Length;
        if (isTemplate)
        {
            columns = TemplateColumns;
            isV2 = true;
        }
        var schemaErrors = ExcelImportSchema.Validate(ws, columns, headerRow);
        if (schemaErrors.Count > 0)
        {
            result.Failed = Math.Max(lastRow - headerRow, 1);
            result.Errors.AddRange(schemaErrors);
            return result;
        }
        var candidates = new Dictionary<int, (CreateRelatedPersonDTO Dto, string[] Links)>();
        for (var row = headerRow + 1; row <= lastRow; row++)
        {
            actor?.HttpContext?.RequestAborted.ThrowIfCancellationRequested();
            try
            {
                var firstName = ExcelImportSchema.CellText(ws.Cell(row, Column(1)));
                var lastName = ExcelImportSchema.CellText(ws.Cell(row, Column(2)));
                var residencyStr = ExcelImportSchema.CellText(ws.Cell(row, Column(3)));
                var jmbg = ExcelImportSchema.CellText(ws.Cell(row, Column(4)));
                var passport = ExcelImportSchema.CellText(ws.Cell(row, Column(5)));
                var fbaId = ExcelImportSchema.CellText(ws.Cell(row, Column(6)));
                var relationBasis = ExcelImportSchema.CellText(ws.Cell(row, Column(7)));
                var specialBasis = ExcelImportSchema.CellText(ws.Cell(row, Column(8)));
                var dateFromStr = ExcelImportSchema.CellText(ws.Cell(row, Column(9)));
                var dateToStr = ExcelImportSchema.CellText(ws.Cell(row, Column(10)));
                var noFamilyStr = ExcelImportSchema.CellText(ws.Cell(row, Column(11)));
                var connBankStr = ExcelImportSchema.CellText(ws.Cell(row, Column(12)));
                var specialRelStr = ExcelImportSchema.CellText(ws.Cell(row, Column(13)));
                var specContStr = ExcelImportSchema.CellText(ws.Cell(row, Column(14)));
                var malusStr = ExcelImportSchema.CellText(ws.Cell(row, Column(15)));

                if (ws.Row(row).Cells(1, columns.Length).All(cell => string.IsNullOrWhiteSpace(cell.GetString())))
                    continue; // Only entirely empty rows may be ignored.

                var issues = new WorkbookRowValidation(result, row);
                var isFamily = RelatedPersonValidator.IsImmediateFamily(specialBasis);
                var isResident = residencyStr.Equals("Rezident", StringComparison.OrdinalIgnoreCase) ||
                    residencyStr.Equals("Resident", StringComparison.OrdinalIgnoreCase);
                var isNonResident = residencyStr.Equals("Nerezident", StringComparison.OrdinalIgnoreCase) ||
                    residencyStr.Equals("Non-resident", StringComparison.OrdinalIgnoreCase) ||
                    residencyStr.Equals("Nonresident", StringComparison.OrdinalIgnoreCase);
                if (!isResident && !isNonResident)
                    issues.Add("residency", BackendMessages.Message("validation.person.residency.import"));
                var residency = isResident ? ResidencyType.Resident : ResidencyType.NonResident;

                DateTime? dateFrom = issues.Read("dateFrom", () => ExcelImportSchema.ParseOptionalDate(dateFromStr, "Datum od"));
                DateTime? dateTo = issues.Read("dateTo", () => ExcelImportSchema.ParseOptionalDate(dateToStr, "Datum do"));

                bool ReadFlag(string value, string field, string label) =>
                    !(isFamily && string.IsNullOrWhiteSpace(value)) && issues.Read(field, () => ParseRequiredBool(value, label));
                var staffValue = isV2 ? ExcelImportSchema.CellText(ws.Cell(row, Column(staffColumn))) : string.Empty;

                var dto = new CreateRelatedPersonDTO
                {
                    FirstName = firstName,
                    LastName = lastName,
                    Residency = residency,
                    JMBG = string.IsNullOrWhiteSpace(jmbg) ? null : jmbg,
                    PassportNumber = string.IsNullOrWhiteSpace(passport) ? null : passport,
                    FBAId = string.IsNullOrWhiteSpace(fbaId) ? null : fbaId,
                    RelationBasis = string.IsNullOrWhiteSpace(relationBasis) ? null : relationBasis,
                    SpecialRelationBasis = string.IsNullOrWhiteSpace(specialBasis) ? null : specialBasis,
                    DateFrom = dateFrom,
                    DateTo = dateTo,
                    IsIdentifiedStaff = !isV2 || ReadFlag(staffValue, "isIdentifiedStaff", "Identifikovani zaposlenik"),
                    DeclarationNoFamilyMembers = isTemplate
                        ? !ReadFlag(noFamilyStr, "hasFamilyMembers", FamilyMembersHeader)
                        : ReadFlag(noFamilyStr, "declarationNoFamilyMembers", "Izjava o nepostojanju članova porodice"),
                    ConnectedWithBank = ReadFlag(connBankStr, "connectedWithBank", "Povezano lice sa Bankom"),
                    SpecialRelationshipWithBank = ReadFlag(specialRelStr, "specialRelationshipWithBank", "Lice u posebnom odnosu sa Bankom"),
                    SpecialContract = ReadFlag(specContStr, "specialContract", "Poseban ugovor"),
                    MalusClawback = ReadFlag(malusStr, "malusClawback", "Malus & Clawback")
                };
                var parentJmbg = isV2 ? ExcelImportSchema.CellText(ws.Cell(row, Column(staffColumn + 1))) : "";
                var parentPassport = isV2 ? ExcelImportSchema.CellText(ws.Cell(row, Column(staffColumn + 2))) : "";
                var parentFbaId = isV2 ? ExcelImportSchema.CellText(ws.Cell(row, Column(staffColumn + 3))) : "";
                var links = WorkbookRelationships.Keys(parentJmbg, parentPassport, parentFbaId);
                foreach (var (field, message) in RelatedPersonValidator.ValidateLinkIdentifiers(parentJmbg, parentPassport, parentFbaId))
                    issues.Add(field, message);
                if (!isFamily && links.Length > 0)
                    issues.Add("relatedToPersonId", BackendMessages.Message("validation.person.link.forbidden"));
                if (isFamily && links.Intersect(WorkbookRelationships.Keys(dto.JMBG, dto.PassportNumber, dto.FBAId)).Any())
                    issues.Add("relatedToPersonId", BackendMessages.Message("validation.person.link.self"));

                ImmediateFamilyPolicy.Apply(dto);
                if (isFamily)
                {
                    void CheckFlag(string value, string field, bool expected)
                    {
                        if (ParseBoolean(value) is { } flag && flag != expected)
                            issues.Add(field, BackendMessages.Message("validation.person.family.flag.conflict"),
                                expected ? "import.family_flag_yes" : "import.family_flag_no");
                    }
                    CheckFlag(staffValue, "isIdentifiedStaff", dto.IsIdentifiedStaff);
                    CheckFlag(noFamilyStr, isTemplate ? "hasFamilyMembers" : "declarationNoFamilyMembers", isTemplate ? !dto.DeclarationNoFamilyMembers : dto.DeclarationNoFamilyMembers);
                    CheckFlag(connBankStr, "connectedWithBank", dto.ConnectedWithBank);
                    CheckFlag(specialRelStr, "specialRelationshipWithBank", dto.SpecialRelationshipWithBank);
                    CheckFlag(specContStr, "specialContract", dto.SpecialContract);
                    CheckFlag(malusStr, "malusClawback", dto.MalusClawback);
                }

                foreach (var (field, message) in RelatedPersonValidator.ValidateFields(dto,
                             isResident || isNonResident, string.IsNullOrWhiteSpace(dateFromStr) || dateFrom.HasValue,
                             string.IsNullOrWhiteSpace(dateToStr) || dateTo.HasValue,
                             validateStaff: !isV2 || IsBoolean(staffValue), validateLink: links.Length == 0))
                    issues.Add(field, message);

                if (!issues.Reject())
                    candidates.Add(row, (dto, links));
            }
            catch (RBBH.ConnectedParties.Exceptions.ValidationException exception)
            {
                result.Failed++;
                result.Errors.Add(BackendMessages.Message("workbook.row.error", row, exception.ErrorMessage));
                result.Details.Add(new(row, exception.Field ?? "row", "validation.invalid", exception.ErrorMessage));
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
            {
                result.Failed++;
                result.Errors.Add(BackendMessages.Message("workbook.row.unreadable", row));
                result.Details.Add(new(row, "row", "import.invalid_row", BackendMessages.Message("workbook.row.invalid.values")));
            }
        }

        if (candidates.Count == 0) return result;

        var choices = await Helpers.CodebookChoices.Load(_dbContext, actor?.HttpContext?.RequestAborted ?? default, "OSNOV_POVEZANOSTI", "OSNOV_POSEBNOG_ODNOSA");
        var lookupKeys = candidates.Values.SelectMany(item =>
            WorkbookRelationships.Keys(item.Dto.JMBG, item.Dto.PassportNumber, item.Dto.FBAId).Concat(item.Links))
            .Distinct(StringComparer.Ordinal).ToArray();
        var lookup = _dbContext.RelatedPersons.AsNoTracking();
        if (_dbContext.Database.IsSqlServer())
            lookup = ImportLookupQuery(lookup, lookupKeys);
        var existing = await lookup.Select(person => new { person.Id, person.JMBG, person.PassportNumber, person.FBAId, person.IsActive }).ToListAsync(actor?.HttpContext?.RequestAborted ?? default);
        var usedJmbgs = existing.Where(person => person.JMBG != null).Select(person => person.JMBG!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var usedPassports = existing.Where(person => person.PassportNumber != null).Select(person => person.PassportNumber!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var usedFbaIds = existing.Where(person => person.FBAId != null).Select(person => person.FBAId!).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var parentIds = existing.Where(person => person.IsActive).SelectMany(person => WorkbookRelationships.Keys(person.JMBG, person.PassportNumber, person.FBAId).Select(key => (key, person.Id)))
            .GroupBy(item => item.key).ToDictionary(group => group.Key, group => group.Select(item => item.Id).Distinct().ToList());
        var importedParents = new Dictionary<string, RelatedPerson>();
        var order = isV2 ? WorkbookRelationships.ParentFirst(ws, headerRow, lastRow, parentIds.Keys.ToHashSet(), staffColumn + 1, Column, columns.Length,
            row => candidates[row].Links.Length > 0, candidates.Keys.ToHashSet())
            : (Ordered: candidates.Keys.ToList(), Blocked: new List<int>());
        var blockedRows = order.Blocked.ToHashSet();

        foreach (var row in order.Ordered.Concat(order.Blocked))
        {
            actor?.HttpContext?.RequestAborted.ThrowIfCancellationRequested();
            var (dto, links) = candidates[row];
            var issues = new WorkbookRowValidation(result, row);
            issues.Check("relationBasis", () => choices.Check("OSNOV_POVEZANOSTI", dto.RelationBasis, "relationBasis"));
            issues.Check("specialRelationBasis", () => choices.Check("OSNOV_POSEBNOG_ODNOSA", dto.SpecialRelationBasis, "specialRelationBasis"));
            RelatedPerson? importedParent = null;
            if (blockedRows.Contains(row))
            {
                issues.Add("relatedToPersonId", BackendMessages.Message("validation.family.import.links"), "import.relationship_cycle");
            }
            else if (links.Length > 0)
            {
                var existingMatches = links.Where(parentIds.ContainsKey).SelectMany(key => parentIds[key]).Distinct().ToArray();
                var importedMatches = links.Where(importedParents.ContainsKey).Select(key => importedParents[key]).Distinct().ToArray();
                if (links.Any(key => !parentIds.ContainsKey(key) && !importedParents.ContainsKey(key)) ||
                    existingMatches.Length + importedMatches.Length != 1)
                    issues.Add("relatedToPersonId", BackendMessages.Message("validation.person.link.ambiguous"));
                else if (existingMatches.Length == 1)
                    dto.RelatedToPersonId = existingMatches[0];
                else
                    importedParent = importedMatches[0];
            }
            if (dto.JMBG is not null && usedJmbgs.Contains(dto.JMBG))
                issues.Add("jmbg", BackendMessages.Message("validation.person.jmbg.duplicate"));
            if (dto.PassportNumber is not null && usedPassports.Contains(dto.PassportNumber))
                issues.Add("passportNumber", BackendMessages.Message("validation.person.passport.duplicate"));
            if (dto.FBAId is not null && usedFbaIds.Contains(dto.FBAId))
                issues.Add("fbaId", BackendMessages.Message("validation.person.fba.duplicate"));
            if (issues.Reject()) continue;

            var entity = new RelatedPerson
            {
                RelatedToPersonId = dto.RelatedToPersonId,
                RelatedToPerson = importedParent,
                FirstName = dto.FirstName,
                LastName = dto.LastName,
                Residency = dto.Residency,
                JMBG = dto.JMBG,
                PassportNumber = dto.PassportNumber?.ToUpperInvariant(),
                FBAId = dto.FBAId,
                RelationBasis = dto.RelationBasis,
                SpecialRelationBasis = dto.SpecialRelationBasis,
                DateFrom = dto.DateFrom,
                DateTo = dto.DateTo,
                IsIdentifiedStaff = dto.IsIdentifiedStaff,
                DeclarationNoFamilyMembers = dto.DeclarationNoFamilyMembers,
                ConnectedWithBank = dto.ConnectedWithBank,
                SpecialRelationshipWithBank = dto.SpecialRelationshipWithBank,
                SpecialContract = dto.SpecialContract,
                MalusClawback = dto.MalusClawback,
                Status = RelatedPersonStatus.Draft,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = createdBy
            };

            _dbContext.RelatedPersons.Add(entity);
            if (dto.JMBG is not null) usedJmbgs.Add(dto.JMBG);
            if (dto.PassportNumber is not null) usedPassports.Add(dto.PassportNumber);
            if (dto.FBAId is not null) usedFbaIds.Add(dto.FBAId);
            foreach (var key in WorkbookRelationships.Keys(dto.JMBG, dto.PassportNumber, dto.FBAId)) importedParents[key] = entity;
            result.Imported++;
        }

        if (result.Imported > 0)
        {
            await new HrRelationshipNotices(_dbContext).StageNewAsync(actor?.HttpContext?.RequestAborted ?? default);
            _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "IMPORT", createdBy, actor, newValues: new { result.Imported, result.Failed }));
            await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);
        }

        return result;
    }

    private static bool IsBoolean(string value) => ParseBoolean(value).HasValue;

    private static bool? ParseBoolean(string value) => value.ToUpperInvariant() switch
    {
        "DA" or "YES" or "TRUE" => true,
        "NE" or "NO" or "FALSE" => false,
        _ => null
    };

    private static bool ParseRequiredBool(string value, string field) =>
        ParseBoolean(value) ?? throw new RBBH.ConnectedParties.Exceptions.ValidationException(
            BackendMessages.Message("workbook.column.boolean.invalid", field));

    // ─── Privatne pomoćne metode ─────────────────────────────────────────────

    // Keep original duplicate and parent resolution in .NET. SQL only eliminates definitely
    // unrelated rows; unusual legacy identity values remain candidates for exact ordinal checks.
    internal static IQueryable<RelatedPerson> ImportLookupQuery(IQueryable<RelatedPerson> source, string[] keys)
    {
        if (keys.Length == 0) return source.Where(_ => false);
        if (keys.Any(key => key.Skip(2).Any(character => !char.IsAsciiLetterOrDigit(character))))
            return source; // Preserve Unicode/punctuation and legacy normalization behavior.
        var jmbgs = keys.Where(key => key.StartsWith("0:", StringComparison.Ordinal)).Select(key => key[2..]).ToArray();
        var passports = keys.Where(key => key.StartsWith("1:", StringComparison.Ordinal)).Select(key => key[2..]).ToArray();
        var fbaIds = keys.Where(key => key.StartsWith("2:", StringComparison.Ordinal)).Select(key => key[2..]).ToArray();
        const string caseInsensitive = "Latin1_General_100_CI_AS";
        const string binary = "Latin1_General_100_BIN2";
        const string unusual = "%[^0-9A-Za-z]%";
        return source.Where(person =>
            (person.JMBG != null && (jmbgs.Contains(EF.Functions.Collate(person.JMBG, caseInsensitive)) ||
                EF.Functions.Like(EF.Functions.Collate(person.JMBG, binary), unusual))) ||
            (person.PassportNumber != null && (passports.Contains(EF.Functions.Collate(person.PassportNumber, caseInsensitive)) ||
                EF.Functions.Like(EF.Functions.Collate(person.PassportNumber, binary), unusual))) ||
            (person.FBAId != null && (fbaIds.Contains(EF.Functions.Collate(person.FBAId, caseInsensitive)) ||
                EF.Functions.Like(EF.Functions.Collate(person.FBAId, binary), unusual))));
    }

    private async Task<bool> RelatedPersonExists(long relatedPersonId)
    {
        return await _dbContext.RelatedPersons.AnyAsync(rp => rp.Id == relatedPersonId);
    }

    /// <summary>
    /// Provjerava da li bi postavljanje <paramref name="newParentId"/> kao roditelja
    /// za <paramref name="memberId"/> kreiralo ciklus u porodičnom stablu
    /// (tj. da li je <paramref name="memberId"/> negdje u lancu predaka od <paramref name="newParentId"/>).
    /// </summary>
    private async Task<bool> CreatesCycle(long memberId, long newParentId)
    {
        var currentId = (long?)newParentId;
        var visited = new HashSet<long>();

        while (currentId.HasValue)
        {
            if (currentId.Value == memberId)
                return true;

            if (!visited.Add(currentId.Value))
                break; // već postojeći ciklus u podacima — prekini da izbjegnemo beskonačnu petlju

            currentId = await _dbContext.FamilyMembers
                .Where(fm => fm.Id == currentId.Value)
                .Select(fm => fm.ParentFamilyMemberId)
                .FirstOrDefaultAsync();
        }

        return false;
    }

    /// <summary>
    /// Gradi hijerarhijsko stablo od ravne liste članova porodice.
    /// Vraća samo korijenske čvorove (ParentFamilyMemberId == null), s rekurzivno
    /// popunjenim <see cref="FamilyMemberResponseDTO.Children"/>.
    /// </summary>
    private static List<FamilyMemberResponseDTO> BuildFamilyTree(List<FamilyMemberResponseDTO> flatList)
    {
        var lookup = flatList.ToLookup(fm => fm.ParentFamilyMemberId);

        void AttachChildren(FamilyMemberResponseDTO node)
        {
            node.Children = lookup[node.Id].ToList();
            foreach (var child in node.Children)
                AttachChildren(child);
        }

        var roots = lookup[null].ToList();
        foreach (var root in roots)
            AttachChildren(root);

        return roots;
    }
}
