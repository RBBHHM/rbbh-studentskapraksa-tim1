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
public partial class RelatedPersonService(
    ConnectedPartiesDbContext dbContext,
    IEmailService emailService,
    IOptions<EmailSettings> emailSettings,
    IHttpContextAccessor? actor = null) : IRelatedPersonService
{
    private readonly ConnectedPartiesDbContext _dbContext = dbContext;
    private readonly IHttpContextAccessor? _actor = actor;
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
        var ct = _actor?.HttpContext?.RequestAborted ?? default;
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

        if (normalizedJmbg is null && normalizedPassport is null && normalizedFba is null)
            return new DuplicateIdentityResponseDTO();

        // Keep the original validation precedence even if different records match.
        // CASE + TOP (1) replaces up to three separate existence queries.
        var match = await query.Where(person =>
                (normalizedJmbg != null && person.JMBG == normalizedJmbg) ||
                (normalizedPassport != null && person.PassportNumber != null && person.PassportNumber.ToUpper() == normalizedPassport) ||
                (normalizedFba != null && person.FBAId != null && person.FBAId.ToUpper() == normalizedFba))
            .Select(person => normalizedJmbg != null && person.JMBG == normalizedJmbg ? 1 :
                normalizedPassport != null && person.PassportNumber != null && person.PassportNumber.ToUpper() == normalizedPassport ? 2 : 3)
            .OrderBy(priority => priority)
            .FirstOrDefaultAsync(_actor?.HttpContext?.RequestAborted ?? default);
        return match switch
        {
            1 => Duplicate("jmbg", BackendMessages.Message("validation.person.identity.jmbg.duplicate")),
            2 => Duplicate("passportNumber", BackendMessages.Message("validation.person.identity.passport.duplicate")),
            3 => Duplicate("fbaId", BackendMessages.Message("validation.person.identity.fba.duplicate")),
            _ => new DuplicateIdentityResponseDTO()
        };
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

        var choices = await Helpers.CodebookChoices.Load(_dbContext, _actor?.HttpContext?.RequestAborted ?? default, "OSNOV_POVEZANOSTI", "OSNOV_POSEBNOG_ODNOSA");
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
        await new HrRelationshipNotices(_dbContext).StageNewAsync(_actor?.HttpContext?.RequestAborted ?? default);
        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "INSERT", korisnik, _actor,
            newValues: entity.Adapt<RelatedPersonResponseDTO>()));
        await _dbContext.SaveChangesAsync(_actor?.HttpContext?.RequestAborted ?? default);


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

        var choices = await Helpers.CodebookChoices.Load(_dbContext, _actor?.HttpContext?.RequestAborted ?? default, "OSNOV_POVEZANOSTI", "OSNOV_POSEBNOG_ODNOSA");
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

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "UPDATE", korisnik, _actor,
            oldValues: before, newValues: entity.Adapt<RelatedPersonResponseDTO>()));
        await _dbContext.SaveChangesAsync(_actor?.HttpContext?.RequestAborted ?? default);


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
            _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "UPDATE", korisnik, _actor,
                oldValues: new { relatedToPersonId = entity.Id }, newValues: new { relatedToPersonId = (long?)null }));
            member.RelatedToPersonId = null;
            member.MarkModified(now);
            member.ModifiedBy = korisnik;
        }

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "DELETE", korisnik, _actor,
            oldValues: before));
        _dbContext.RelatedPersons.Remove(entity);
        await _dbContext.SaveChangesAsync(_actor?.HttpContext?.RequestAborted ?? default);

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

        if (Helpers.RegistryVerification.IsOwnRecord(entity.CreatedBy, korisnik, _actor))
            return Result<RelatedPersonResponseDTO>.ValidationError(BackendMessages.Message("errors.verification.self.denied"),
                code: Helpers.RegistryVerification.SelfDenied);

        await Helpers.RegistryVerification.RequireSharedRoleAsync(_dbContext, entity.CreatedBy, _actor,
            RBBH.ConnectedParties.Helpers.Constants.ApplicationAccessRoles.PhysicalPersons,
            RBBH.ConnectedParties.Helpers.Constants.ApplicationPermissions.PhysicalPersonsEdit);

        var before = new { status = entity.Status.ToString(), verifiedBy = entity.VerifiedBy, verifiedAt = entity.VerifiedAt };
        entity.Status = RelatedPersonStatus.Verified;
        entity.VerifiedBy = korisnik;
        entity.VerifiedAt = DateTime.UtcNow;
        entity.ModifiedBy = korisnik;
        entity.MarkModified(DateTime.UtcNow);

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "VERIFY", korisnik, _actor,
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
                .SingleOrDefaultAsync(_actor?.HttpContext?.RequestAborted ?? default);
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
            .ToListAsync(_actor?.HttpContext?.RequestAborted ?? default);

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

        var members = await ReadFamilyMembers(relatedPersonId);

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

        var members = await ReadFamilyMembers(relatedPersonId);

        var dtos = members.Adapt<List<FamilyMemberResponseDTO>>();
        var tree = BuildFamilyTree(dtos);

        return Result<List<FamilyMemberResponseDTO>>.Success(tree);
    }

    private Task<List<FamilyMember>> ReadFamilyMembers(long relatedPersonId) =>
        _dbContext.FamilyMembers.AsNoTracking()
            .Where(member => member.RelatedPersonId == relatedPersonId)
            .OrderBy(member => member.CreatedAt)
            .ToListAsync(_actor?.HttpContext?.RequestAborted ?? default);

    // ─── FamilyMember — CREATE / UPDATE / DELETE ────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<FamilyMemberResponseDTO>> AddFamilyMember(long relatedPersonId, CreateFamilyMemberDTO dto, string korisnik)
    {
        var validationError = RelatedPersonValidator.Validate(dto);
        if (validationError is not null)
            return Result<FamilyMemberResponseDTO>.ValidationError(validationError);

        var ct = _actor?.HttpContext?.RequestAborted ?? default;
        // Check the requested parent with EXISTS rather than materializing the whole family.
        // Preserve declaration-before-parent validation and the active-root query filter.
        var root = await _dbContext.RelatedPersons.AsNoTracking()
            .Where(rp => rp.Id == relatedPersonId)
            .Select(rp => new
            {
                Person = rp,
                ParentExists = !dto.ParentFamilyMemberId.HasValue ||
                    rp.FamilyMembers.Any(fm => fm.Id == dto.ParentFamilyMemberId && fm.IsActive)
            })
            .FirstOrDefaultAsync(ct);

        if (root is null)
            return Result<FamilyMemberResponseDTO>.NotFoundError(
                BackendMessages.Message("validation.person.id.missing", relatedPersonId));

        var declarationError = RelatedPersonValidator.ValidateCanAddFamilyMember(root.Person);
        if (declarationError is not null)
            return Result<FamilyMemberResponseDTO>.ValidationError(declarationError);

        if (!root.ParentExists)
            return Result<FamilyMemberResponseDTO>.ValidationError(
                BackendMessages.Message("validation.family.parent.missing"));

        var entity = dto.Adapt<FamilyMember>();
        entity.RelatedPersonId = relatedPersonId;
        entity.IsActive = true;
        entity.CreatedAt = DateTime.UtcNow;
        entity.CreatedBy = korisnik;

        if (!string.IsNullOrWhiteSpace(entity.JMBG))
            entity.JMBG = entity.JMBG.Trim();

        _dbContext.FamilyMembers.Add(entity);
        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("FamilyMember", "INSERT", korisnik, _actor,
            newValues: entity.Adapt<FamilyMemberResponseDTO>()));
        await _dbContext.SaveChangesAsync(_actor?.HttpContext?.RequestAborted ?? default);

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

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("FamilyMember", "UPDATE", korisnik, _actor,
            oldValues: before, newValues: entity.Adapt<FamilyMemberResponseDTO>()));
        await _dbContext.SaveChangesAsync(_actor?.HttpContext?.RequestAborted ?? default);

        return Result<FamilyMemberResponseDTO>.Success(entity.Adapt<FamilyMemberResponseDTO>());
    }

    /// <inheritdoc/>
    public async Task<Result<bool>> DeleteFamilyMember(long relatedPersonId, long familyMemberId, string korisnik)
    {
        var ct = _actor?.HttpContext?.RequestAborted ?? default;
        // Ignore filters on both parent and children: inactive historical dependants
        // still block deletion. Track only the entity that can actually be deleted.
        var candidate = await _dbContext.FamilyMembers
            .IgnoreQueryFilters()
            .AsTracking()
            .Where(fm => fm.Id == familyMemberId && fm.RelatedPersonId == relatedPersonId)
            .Select(fm => new { Entity = fm, HasChildren = fm.ChildFamilyMembers.Any() })
            .FirstOrDefaultAsync(ct);

        if (candidate is null)
            return Result<bool>.NotFoundError(
                BackendMessages.Message("validation.family.id.missing", familyMemberId, relatedPersonId));

        if (candidate.HasChildren)
            return Result<bool>.ValidationError(
                BackendMessages.Message("validation.family.children.delete"));

        var entity = candidate.Entity;
        var before = entity.Adapt<FamilyMemberResponseDTO>();

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("FamilyMember", "DELETE", korisnik, _actor,
            oldValues: before));
        _dbContext.FamilyMembers.Remove(entity);
        await _dbContext.SaveChangesAsync(_actor?.HttpContext?.RequestAborted ?? default);

        return Result<bool>.Success(true);
    }

    private async Task<bool> RelatedPersonExists(long relatedPersonId)
    {
        return await _dbContext.RelatedPersons.AnyAsync(rp => rp.Id == relatedPersonId, _actor?.HttpContext?.RequestAborted ?? default);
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
                .FirstOrDefaultAsync(_actor?.HttpContext?.RequestAborted ?? default);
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
