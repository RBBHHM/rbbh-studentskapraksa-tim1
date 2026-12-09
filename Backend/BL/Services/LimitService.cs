using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.Limiti;
using RBBH.ConnectedParties.DL.Entities.Limiti;
using RBBH.ConnectedParties.DL.Entities.LegalEntity;
using RBBH.ConnectedParties.DL.Entities.Report;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions.Validations;
using Microsoft.EntityFrameworkCore;
using System.Globalization;
using System.Text.Json;
using RBBH.ConnectedParties.DL.DTO;
using RBBH.ConnectedParties.Helpers.Excel;

namespace RBBH.ConnectedParties.BL.Services;

/// <summary>
/// Implementacija CRUD operacija nad limitima.
/// </summary>
public class LimitService(ConnectedPartiesDbContext dbContext, IHttpContextAccessor? actor = null) : ILimitService
{
    private readonly ConnectedPartiesDbContext _dbContext = dbContext;

    // ─── READ ───────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public Task<Result<List<LimitResponseDTO>>> GetAll(long? legalEntityId = null, string? matbroj = null) =>
        GetAsOf(legalEntityId, matbroj, DateTime.UtcNow.Date, actor?.HttpContext?.RequestAborted ?? default);

    public Task<Result<List<LimitResponseDTO>>> GetAsOf(long? legalEntityId, string? matbroj, DateTime asOf, CancellationToken ct) =>
        Read(legalEntityId, matbroj, asOf, ct, null);
    public Task<Result<List<LimitResponseDTO>>> ExportData(long? legalEntityId, string? matbroj, DateTime? asOf, CancellationToken ct) =>
        Read(legalEntityId, matbroj, asOf ?? DateTime.UtcNow.Date, ct, 5000);
    private async Task<Result<List<LimitResponseDTO>>> Read(long? legalEntityId, string? matbroj, DateTime asOf, CancellationToken ct, int? maximum)
    {
        var query = BaseQuery();

        if (legalEntityId.HasValue)
            query = query.Where(x => x.Limit.LegalEntityId == legalEntityId.Value);
        else if (!string.IsNullOrWhiteSpace(matbroj))
            query = query.Where(x => x.Entity.MaticniBroj == matbroj.Trim() || x.Entity.Matbroj == matbroj.Trim());

        IQueryable<LimitJoinRow> ordered = query.OrderBy(x => x.Entity.Name).ThenBy(x => x.Limit.Id);
        if (maximum.HasValue) ordered = ordered.Take(maximum.Value + 1);
        var items = await ordered.Select(ResponseProjection).ToListAsync(ct);
        if (maximum.HasValue && items.Count > maximum.Value)
            return Result<List<LimitResponseDTO>>.ValidationError(BackendMessages.Message("errors.workbook.export.limit"));
        await ApplyGlobalCapitalWhenNeeded(items, asOf, asOf.Date != DateTime.UtcNow.Date, ct);

        return Result<List<LimitResponseDTO>>.Success(items);
    }

    public async Task<ReferencePage<LimitResponseDTO>> Page(long? legalEntityId, string? search, int page, int pageSize, CancellationToken ct, DateTime? asOf = null)
    {
        if (search?.Length > 200) throw new RBBH.ConnectedParties.Exceptions.BusinessRuleException(400, "registry.invalid_search");
        page = Math.Clamp(page, 1, 1_000_000); pageSize = Math.Clamp(pageSize, 1, 100);
        var query = BaseQuery();
        if (legalEntityId.HasValue) query = query.Where(row => row.Entity.Id == legalEntityId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            var searchResident = true.ToString().ToUpperInvariant().Contains(term);
            var searchNonresident = false.ToString().ToUpperInvariant().Contains(term);
            query = query.Where(row => row.Entity.Name.ToUpper().Contains(term) ||
                row.Limit.TipLimita.ToUpper().Contains(term) || row.Limit.CreatedBy.ToUpper().Contains(term) ||
                (row.Limit.ModifiedBy != null && row.Limit.ModifiedBy.ToUpper().Contains(term)) ||
                (row.Limit.Komentar != null && row.Limit.Komentar.ToUpper().Contains(term)) ||
                (row.Entity.FbaId != null && row.Entity.FbaId.ToUpper().Contains(term)) ||
                (row.Entity.TaxNumber != null && row.Entity.TaxNumber.Contains(term)) ||
                (row.Entity.MaticniBroj != null && row.Entity.MaticniBroj.ToUpper().Contains(term)) ||
                (row.Entity.Matbroj != null && row.Entity.Matbroj.ToUpper().Contains(term)) ||
                row.Limit.Id.ToString().Contains(term) || row.Entity.Id.ToString().Contains(term) ||
                (row.Limit.OdobreniLimit.HasValue && row.Limit.OdobreniLimit.Value.ToString().Contains(term)) ||
                (row.Limit.MaksimalnaOcekivanaUtilizacija.HasValue && row.Limit.MaksimalnaOcekivanaUtilizacija.Value.ToString().Contains(term)) ||
                (searchResident && row.Entity.IsResident) || (searchNonresident && !row.Entity.IsResident));
        }
        var items = await query.OrderBy(row => row.Entity.Name).ThenBy(row => row.Limit.Id).Skip((page - 1) * pageSize).Take(pageSize)
            .Select(ResponseProjection).ToListAsync(ct);
        var total = page == 1 && items.Count < pageSize ? items.Count : await query.CountAsync(ct);
        await ApplyGlobalCapitalWhenNeeded(items, asOf, asOf.HasValue, ct);
        return new(items, total, page, pageSize);
    }

    /// <inheritdoc/>
    public async Task<Result<LimitResponseDTO>> GetByID(int id)
    {
        if (id < 1)
            return Result<LimitResponseDTO>.ValidationError(BackendMessages.Message("validation.identifier.invalid"));

        var item = await BaseQuery()
            .Where(x => x.Limit.Id == id)
            .Select(ResponseProjection)
            .FirstOrDefaultAsync();

        if (item is null)
            return Result<LimitResponseDTO>.NotFoundError(BackendMessages.Message("validation.limits.id.missing", id));

        if (item.CapitalId is null) ApplyCapital(item, await GetGlobalCapitalAsync());

        return Result<LimitResponseDTO>.Success(item);
    }

    // ─── CREATE ─────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<LimitResponseDTO>> Create(CreateLimitDTO dto, string korisnik)
    {
        var validacija = await ValidateDto(dto.LegalEntityId, dto.TipLimita, dto.OdobreniLimit, dto.MaksimalnaOcekivanaUtilizacija, dto.Komentar);
        if (validacija is not null)
            return validacija;

        var entitet = new Limit
        {
            LegalEntityId = dto.LegalEntityId,
            TipLimita = dto.TipLimita.Trim().ToUpper(),
            OdobreniLimit = dto.OdobreniLimit,
            MaksimalnaOcekivanaUtilizacija = dto.MaksimalnaOcekivanaUtilizacija,
            RokOcekivaneUtilizacije = dto.RokOcekivaneUtilizacije,
            Komentar = dto.Komentar?.Trim(),
            CreatedAt = DateTime.UtcNow,
            CreatedBy = korisnik,
        };

        var ids = await PersistNew([entitet], korisnik, "INSERT", actor?.HttpContext?.RequestAborted ?? default);
        return await GetByID(ids[0]);
    }

    // ─── UPDATE ─────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public async Task<Result<LimitResponseDTO>> Update(int id, UpdateLimitDTO dto, string korisnik)
    {
        if (id < 1)
            return Result<LimitResponseDTO>.ValidationError(BackendMessages.Message("validation.identifier.invalid"));

        var validacija = await ValidateDto(dto.LegalEntityId, dto.TipLimita, dto.OdobreniLimit, dto.MaksimalnaOcekivanaUtilizacija, dto.Komentar);
        if (validacija is not null)
            return validacija;

        var entitet = await _dbContext.Limiti
            .AsTracking()
            .FirstOrDefaultAsync(x => x.Id == id);

        if (entitet is null)
            return Result<LimitResponseDTO>.NotFoundError(BackendMessages.Message("validation.limits.id.missing", id));

        var before = Snapshot(entitet);
        entitet.LegalEntityId = dto.LegalEntityId;
        entitet.CapitalId ??= (await GetGlobalCapitalAsync())?.Id;
        entitet.TipLimita = dto.TipLimita.Trim().ToUpper();
        entitet.OdobreniLimit = dto.OdobreniLimit;
        entitet.MaksimalnaOcekivanaUtilizacija = dto.MaksimalnaOcekivanaUtilizacija;
        entitet.RokOcekivaneUtilizacije = dto.RokOcekivaneUtilizacije;
        entitet.Komentar = dto.Komentar?.Trim();
        entitet.ModifiedAt = DateTime.UtcNow;
        entitet.ModifiedBy = korisnik;

        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("Limit", "UPDATE", korisnik, actor, before, Snapshot(entitet)));
        await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);
        return await GetByID(entitet.Id);
    }

    // ─── DELETE ─────────────────────────────────────────────────────────────

    /// <inheritdoc/>
    public Task<Result<bool>> Delete(int id) => Delete(id, actor?.HttpContext is { } context ? Helpers.AuthenticatedActor.Username(context.User) : "");
    public async Task<Result<bool>> Delete(int id, string korisnik)
    {
        if (id < 1)
            return Result<bool>.ValidationError(BackendMessages.Message("validation.identifier.invalid"));

        var entitet = await _dbContext.Limiti
            .AsTracking()
            .FirstOrDefaultAsync(x => x.Id == id);

        if (entitet is null)
            return Result<bool>.NotFoundError(BackendMessages.Message("validation.limits.id.missing", id));

        if (string.IsNullOrWhiteSpace(korisnik)) throw new Helpers.MissingActorIdentityException();
        _dbContext.Limiti.Remove(entitet);
        _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("Limit", "DELETE", korisnik, actor, Snapshot(entitet)));
        await _dbContext.SaveChangesAsync(actor?.HttpContext?.RequestAborted ?? default);

        return Result<bool>.Success(true);
    }

    private static readonly string[] ImportHeaders = ["Naziv", "Rezidentnost", "FBA ID", "Porezni broj", "Matični broj", "Matbroj", "Tip limita", "Odobreni limit", "Maksimalna očekivana utilizacija", "Rok očekivane utilizacije", "Komentar", "Regulatorni kapital", "Osnovni kapital", "Datum kapitala", "Kreirao", "Kreirano", "Izmijenio", "Izmijenjeno"];
    private const int TemplateColumnCount = 11;

    internal static byte[] CreateImportTemplate(IReadOnlyDictionary<string, IReadOnlyList<string>> dropdowns) => RegistryExcelExporter.CreateTemplate(
        "Limiti", ImportHeaders[..TemplateColumnCount], dropdowns, 3, 4, 5, 6);

    public async Task<ImportResultDTO> Import(Stream stream, string korisnik, CancellationToken ct)
    {
        using var workbook = ExcelImportSchema.OpenWorkbook(stream); var sheet = workbook.Worksheet(1);
        var headerRow = ExcelImportSchema.FindRegistryHeaderRow(sheet, "Limiti");
        var lastRow = sheet.LastRowUsed()?.RowNumber() ?? headerRow; var count = sheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        var result = new ImportResultDTO();
        var columns = ImportHeaders.Take(count is TemplateColumnCount or 14 ? count : ImportHeaders.Length).Select(header => new ExcelImportSchema.Column(header, header)).ToArray();
        var errors = ExcelImportSchema.Validate(sheet, columns, headerRow);
        if (errors.Count > 0) { result.Failed = Math.Max(1, lastRow - headerRow); result.Errors.AddRange(errors); return result; }
        var identity = await ImportPartyMatchesAsync(sheet, headerRow, lastRow, ct);
        var types = (await _dbContext.CodeLists.Where(row => row.Definition!.Name == "VRSTE_LIMITA" && !_dbContext.CodeListDefinitions.Any(definition => definition.Name == row.Definition!.Name && !definition.IsActive)).Select(row => row.Kod).ToListAsync(ct)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var pending = new List<(int Row, Limit Value)>(); var fileKeys = new HashSet<RowKey>();
        void Failure(int row, string field, string code, string message)
        { result.Failed++; result.Errors.Add(BackendMessages.Message("workbook.row.error", row, message)); result.Details.Add(new(row, field, code, message)); }
        for (var row = headerRow + 1; row <= lastRow; row++)
        {
            ct.ThrowIfCancellationRequested();
            if (sheet.Row(row).Cells(1, 11).All(cell => string.IsNullOrWhiteSpace(cell.GetString()))) continue;
            try
            {
                var keys = PartyKeys(sheet, row);
                var matches = keys.Where(identity.ContainsKey).SelectMany(key => identity[key]).Distinct().ToArray();
                if (keys.Length == 0 || keys.Any(key => !identity.ContainsKey(key)) || matches.Length != 1)
                    throw new RBBH.ConnectedParties.Exceptions.ValidationException("legalEntityId", BackendMessages.Message("validation.limits.identity.ambiguous"));
                var type = ExcelImportSchema.CellText(sheet.Cell(row, 7)).ToUpperInvariant();
                var approved = Amount(sheet.Cell(row, 8), "odobreniLimit"); var utilization = Amount(sheet.Cell(row, 9), "maksimalnaOcekivanaUtilizacija");
                var comment = ExcelImportSchema.CellText(sheet.Cell(row, 11));
                var fieldError = ValidateFields(type, approved, utilization, comment);
                if (fieldError is not null) throw new RBBH.ConnectedParties.Exceptions.ValidationException("row", fieldError);
                if (!types.Contains(type)) throw new RBBH.ConnectedParties.Exceptions.ValidationException("tipLimita", BackendMessages.Message("validation.limits.type.inactive"));
                var due = ExcelImportSchema.CellText(sheet.Cell(row, 10)); DateTime? date = null;
                if (due.Length > 0)
                {
                    if (!DateTime.TryParse(due, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed) &&
                        !DateTime.TryParse(due, CultureInfo.GetCultureInfo("bs-BA"), DateTimeStyles.None, out parsed))
                        throw new RBBH.ConnectedParties.Exceptions.ValidationException("rokOcekivaneUtilizacije", BackendMessages.Message("validation.limits.date.invalid"));
                    date = parsed;
                }
                var value = new Limit { LegalEntityId = matches[0], TipLimita = type, OdobreniLimit = approved, MaksimalnaOcekivanaUtilizacija = utilization,
                    RokOcekivaneUtilizacije = date, Komentar = string.IsNullOrWhiteSpace(comment) ? null : comment, CreatedBy = korisnik, CreatedAt = DateTime.UtcNow };
                if (!fileKeys.Add(Key(value))) { Failure(row, "row", "import.duplicate", BackendMessages.Message("validation.limits.import.duplicate")); continue; }
                pending.Add((row, value));
            }
            catch (RBBH.ConnectedParties.Exceptions.ValidationException error) { Failure(row, error.Field ?? "row", "validation.invalid", error.ErrorMessage); }
            catch (Exception error) when (error is FormatException or ArgumentException or OverflowException)
            { Failure(row, "row", "import.invalid_row", BackendMessages.Message("workbook.row.invalid.values")); }
        }
        var ids = pending.Select(item => item.Value.LegalEntityId).Distinct().ToArray();
        var existing = (await _dbContext.Limiti.AsNoTracking().Where(row => ids.Contains(row.LegalEntityId)).ToListAsync(ct)).Select(Key).ToHashSet();
        var accepted = new List<Limit>();
        foreach (var item in pending)
            if (existing.Contains(Key(item.Value))) Failure(item.Row, "row", "import.duplicate", BackendMessages.Message("validation.limits.import.existing"));
            else accepted.Add(item.Value);
        if (accepted.Count > 0) { await PersistNew(accepted, korisnik, "IMPORT", ct); result.Imported = accepted.Count; }
        return result;
    }
    private async Task<Dictionary<string, HashSet<long>>> ImportPartyMatchesAsync(ClosedXML.Excel.IXLWorksheet sheet,
        int headerRow, int lastRow, CancellationToken ct)
    {
        var keys = Enumerable.Range(headerRow + 1, lastRow - headerRow).SelectMany(row => PartyKeys(sheet, row)).ToHashSet();
        var matches = new Dictionary<string, HashSet<long>>();
        foreach (var batch in keys.Chunk(350))
        {
            var tax = Values(0);
            var fba = Values(1);
            var registration = Values(2);
            var matbroj = Values(3);

            var parties = await _dbContext.LegalEntities.AsNoTracking()
                .Where(row =>
                    row.TaxNumber != null && tax.Contains(row.TaxNumber.Trim().ToUpper()) ||
                    row.FbaId != null && fba.Contains(row.FbaId.Trim().ToUpper()) ||
                    row.MaticniBroj != null && registration.Contains(row.MaticniBroj.Trim().ToUpper()) ||
                    row.Matbroj != null && matbroj.Contains(row.Matbroj.Trim().ToUpper()))
                .Select(row => new { row.Id, row.TaxNumber, row.FbaId, row.MaticniBroj, row.Matbroj }).ToListAsync(ct);

            foreach (var party in parties)
                foreach (var key in PartyKeys(party.TaxNumber, party.FbaId, party.MaticniBroj, party.Matbroj).Where(keys.Contains))
                {
                    if (!matches.TryGetValue(key, out var ids)) matches[key] = ids = [];
                    ids.Add(party.Id);
                }

            string[] Values(int kind) => batch.Where(key => key[0] == '0' + kind).Select(key => key[2..]).ToArray();
        }
        return matches;
    }

    private static string[] PartyKeys(ClosedXML.Excel.IXLWorksheet sheet, int row) =>
        PartyKeys(ExcelImportSchema.CellText(sheet.Cell(row, 4)), ExcelImportSchema.CellText(sheet.Cell(row, 3)),
            ExcelImportSchema.CellText(sheet.Cell(row, 5)), ExcelImportSchema.CellText(sheet.Cell(row, 6)));

    private static string[] PartyKeys(params string?[] values) =>
        values.Select((value, index) => WorkbookRelationships.Key(index, value)).OfType<string>().ToArray();

    private static decimal? Amount(ClosedXML.Excel.IXLCell cell, string field)
    {
        if (string.IsNullOrWhiteSpace(cell.GetString())) return null;
        if (cell.DataType == ClosedXML.Excel.XLDataType.Number && cell.TryGetValue<decimal>(out var number)) return number;
        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        var text = cell.GetString().Trim();
        if (decimal.TryParse(text, styles, CultureInfo.InvariantCulture, out number) || decimal.TryParse(text, styles, CultureInfo.GetCultureInfo("bs-BA"), out number)) return number;
        throw new RBBH.ConnectedParties.Exceptions.ValidationException(field, "Unesite ispravan iznos bez separatora hiljada.");
    }

    private static object Snapshot(Limit row) => new { row.CapitalId, row.LegalEntityId, row.TipLimita, row.OdobreniLimit, row.MaksimalnaOcekivanaUtilizacija, row.RokOcekivaneUtilizacije, row.Komentar };
    private static string? ValidateFields(string? type, decimal? approved, decimal? utilization, string? comment)
    {
        const decimal maximum = 9_999_999_999_999_999.99m;
        if (string.IsNullOrWhiteSpace(type)) return BackendMessages.Message("validation.limits.type.required");
        if (type.Length > 100) return BackendMessages.Message("validation.limits.type.length");
        if (approved < 0) return BackendMessages.Message("validation.limits.approved.negative");
        if (utilization < 0) return BackendMessages.Message("validation.limits.utilization.negative");
        if (comment?.Length > 1000) return BackendMessages.Message("validation.limits.comment.length");
        if (new[] { approved, utilization }.Any(value => value.HasValue && (value < 0 || value > maximum || decimal.Round(value.Value, 2) != value.Value)))
            return BackendMessages.Message("validation.limits.amount.precision");
        return null;
    }
    private sealed record RowKey(long Party, string Type, string? Approved, string? Utilization, long? Due, string? Comment);
    private static RowKey Key(Limit row) => new(row.LegalEntityId, row.TipLimita.Trim().ToUpperInvariant(),
        row.OdobreniLimit?.ToString("G29", CultureInfo.InvariantCulture), row.MaksimalnaOcekivanaUtilizacija?.ToString("G29", CultureInfo.InvariantCulture),
        row.RokOcekivaneUtilizacije?.Ticks, string.IsNullOrWhiteSpace(row.Komentar) ? null : row.Komentar.Trim());
    private static Limit Copy(Limit row) => new() { LegalEntityId = row.LegalEntityId, TipLimita = row.TipLimita, OdobreniLimit = row.OdobreniLimit,
        MaksimalnaOcekivanaUtilizacija = row.MaksimalnaOcekivanaUtilizacija, RokOcekivaneUtilizacije = row.RokOcekivaneUtilizacije, Komentar = row.Komentar,
        CreatedAt = row.CreatedAt, CreatedBy = row.CreatedBy };
    private async Task<int[]> PersistNew(IReadOnlyList<Limit> templates, string username, string action, CancellationToken ct)
    {
        long? auditId = null;
        return await _dbContext.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            // If commit acknowledgement was lost, retry returns its existing IDs instead of writing duplicates.
            var previous = auditId is { } committedId
                ? await _dbContext.AuditLogs.AsNoTracking().SingleOrDefaultAsync(row => row.Id == committedId, ct)
                : null;
            if (previous is not null)
            {
                using var saved = JsonDocument.Parse(previous.NewValues!);
                return saved.RootElement.GetProperty("ids").EnumerateArray().Select(value => value.GetInt32()).ToArray();
            }
            var rows = templates.Select(Copy).ToArray();
            RBBH.ConnectedParties.DL.Entities.Audit.AuditLog? audit = null;
            await using var transaction = _dbContext.Database.IsRelational()
                ? await _dbContext.Database.BeginTransactionAsync(action == "IMPORT"
                    ? System.Data.IsolationLevel.Serializable : System.Data.IsolationLevel.ReadCommitted, ct)
                : null;
            try
            {
                if (action == "IMPORT")
                {
                    var partyIds = rows.Select(row => row.LegalEntityId).Distinct().ToArray();
                    var persistedRows = await _dbContext.Limiti.AsNoTracking()
                        .Where(row => partyIds.Contains(row.LegalEntityId)).ToListAsync(ct);
                    var persistedKeys = persistedRows.Select(Key).ToHashSet();
                    if (rows.Any(row => persistedKeys.Contains(Key(row))))
                        throw new Exceptions.BusinessRuleException(409, "request.concurrent_change", BackendMessages.Message("validation.limits.import.existing"));
                }

                var capital = await GetGlobalCapitalAsync(ct: ct);
                foreach (var row in rows) row.CapitalId = capital?.Id;
                _dbContext.Limiti.AddRange(rows);
                if (_dbContext.Database.IsRelational()) await _dbContext.SaveChangesAsync(ct);
                var ids = rows.Select(row => row.Id).ToArray();
                audit = Helpers.BusinessAudit.Create("Limit", action, username, actor,
                    newValues: new { ids, values = rows.Select(Snapshot).ToArray() });
                _dbContext.AuditLogs.Add(audit);
                await _dbContext.SaveChangesAsync(ct);
                auditId = audit.Id;
                if (transaction is not null) await transaction.CommitAsync(ct);
                return ids;
            }
            catch
            {
                foreach (var row in rows) _dbContext.Entry(row).State = EntityState.Detached;
                if (audit is not null) _dbContext.Entry(audit).State = EntityState.Detached;
                throw;
            }
        });
    }

    // ─── Privatne metode ────────────────────────────────────────────────────

    private sealed class LimitJoinRow
    {
        public required Limit Limit { get; init; }
        public required LegalEntity Entity { get; init; }
        public DL.Entities.Report.Capital? Capital { get; init; }
    }

    private IQueryable<LimitJoinRow> BaseQuery() =>
        from limit in _dbContext.Limiti.AsNoTracking()
        join entity in _dbContext.LegalEntities.AsNoTracking() on limit.LegalEntityId equals entity.Id
        select new LimitJoinRow { Limit = limit, Entity = entity, Capital = limit.Capital };

    /// <summary>Kapital je jedan globalni zapis — čita se odvojeno i primjenjuje na svaki Limit red.</summary>
    private Task<DL.DTO.Report.CapitalDTO?> GetGlobalCapitalAsync(DateTime? asOf = null, CancellationToken ct = default) =>
        CapitalHistory.AsOf(_dbContext, asOf ?? DateTime.UtcNow.Date, ct);

    private static void ApplyCapital(LimitResponseDTO dto, DL.DTO.Report.CapitalDTO? capital)
    {
        dto.RegulatorniKapital = capital?.RegulatoryCapital;
        dto.OsnovniKapital = capital?.CoreCapital;
        dto.DatumKapitala = capital?.CapitalDate;
    }

    private async Task ApplyGlobalCapitalWhenNeeded(List<LimitResponseDTO> items, DateTime? asOf, bool overrideStored, CancellationToken ct)
    {
        if (!items.Any(item => overrideStored || item.CapitalId is null)) return;
        var capital = await GetGlobalCapitalAsync(asOf, ct);
        foreach (var item in items)
            if (overrideStored || item.CapitalId is null) ApplyCapital(item, capital);
    }

    private static readonly System.Linq.Expressions.Expression<Func<LimitJoinRow, LimitResponseDTO>> ResponseProjection = row => new()
    {
        Id = row.Limit.Id,
        CapitalId = row.Limit.CapitalId,
        LegalEntityId = row.Limit.LegalEntityId,
        RegulatorniKapital = row.Capital == null ? null : row.Capital.RegulatoryCapital,
        OsnovniKapital = row.Capital == null ? null : row.Capital.CoreCapital,
        DatumKapitala = row.Capital == null ? null : row.Capital.CapitalDate,
        Naziv = row.Entity.Name,
        IsResident = row.Entity.IsResident,
        FbaId = row.Entity.FbaId,
        TaxNumber = row.Entity.TaxNumber,
        MaticniBroj = row.Entity.MaticniBroj,
        Matbroj = row.Entity.Matbroj,
        TipLimita = row.Limit.TipLimita,
        OdobreniLimit = row.Limit.OdobreniLimit,
        MaksimalnaOcekivanaUtilizacija = row.Limit.MaksimalnaOcekivanaUtilizacija,
        RokOcekivaneUtilizacije = row.Limit.RokOcekivaneUtilizacije,
        Komentar = row.Limit.Komentar,
        CreatedAt = row.Limit.CreatedAt,
        CreatedBy = row.Limit.CreatedBy,
        ModifiedAt = row.Limit.ModifiedAt,
        ModifiedBy = row.Limit.ModifiedBy,
    };

    /// <summary>
    /// Validacije: pravno lice mora postojati, tip limita je obavezan i mora postojati
    /// kao aktivna vrijednost šifarnika VrstaLimita, iznosi ne mogu biti negativni.
    /// </summary>
    private async Task<Result<LimitResponseDTO>?> ValidateDto(
        long legalEntityId,
        string tipLimita,
        decimal? odobreniLimit,
        decimal? maksimalnaOcekivanaUtilizacija, string? komentar)
    {
        if (legalEntityId == 0)
            return Result<LimitResponseDTO>.ValidationError(BackendMessages.Message("validation.limits.legal.required"));

        var legalEntityExists = await _dbContext.LegalEntities.AsNoTracking()
            .AnyAsync(e => e.Id == legalEntityId && e.IsActive);
        if (!legalEntityExists)
            return Result<LimitResponseDTO>.ValidationError(BackendMessages.Message("validation.limits.legal.missing"));

        var fieldsError = ValidateFields(tipLimita, odobreniLimit, maksimalnaOcekivanaUtilizacija, komentar);
        if (fieldsError is not null) return Result<LimitResponseDTO>.ValidationError(fieldsError);
        var kod = tipLimita.Trim().ToUpper();
        var tipLimitaPostoji = await _dbContext.CodeLists.AsNoTracking()
            .AnyAsync(c => c.Definition!.Name.ToUpper() == "VRSTE_LIMITA" && c.Kod.ToUpper() == kod && c.Aktivan && !_dbContext.CodeListDefinitions.Any(definition => definition.Name == c.Definition!.Name && !definition.IsActive));
        if (!tipLimitaPostoji)
            return Result<LimitResponseDTO>.ValidationError(BackendMessages.Message("validation.limits.type.unknown", tipLimita));

        return null;
    }
}
