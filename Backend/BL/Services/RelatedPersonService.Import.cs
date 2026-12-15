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

// Workbook schema and import stay on the same service and DbContext.
public partial class RelatedPersonService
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
            _actor?.HttpContext?.RequestAborted.ThrowIfCancellationRequested();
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

        var choices = await Helpers.CodebookChoices.Load(_dbContext, _actor?.HttpContext?.RequestAborted ?? default, "OSNOV_POVEZANOSTI", "OSNOV_POSEBNOG_ODNOSA");
        var lookupKeys = candidates.Values.SelectMany(item =>
            WorkbookRelationships.Keys(item.Dto.JMBG, item.Dto.PassportNumber, item.Dto.FBAId).Concat(item.Links))
            .Distinct(StringComparer.Ordinal).ToArray();
        var lookup = _dbContext.RelatedPersons.AsNoTracking();
        if (_dbContext.Database.IsSqlServer())
            lookup = ImportLookupQuery(lookup, lookupKeys);
        var existing = await lookup.Select(person => new { person.Id, person.JMBG, person.PassportNumber, person.FBAId, person.IsActive }).ToListAsync(_actor?.HttpContext?.RequestAborted ?? default);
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
            _actor?.HttpContext?.RequestAborted.ThrowIfCancellationRequested();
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
            await new HrRelationshipNotices(_dbContext).StageNewAsync(_actor?.HttpContext?.RequestAborted ?? default);
            _dbContext.AuditLogs.Add(Helpers.BusinessAudit.Create("RelatedPerson", "IMPORT", createdBy, _actor, newValues: new { result.Imported, result.Failed }));
            await _dbContext.SaveChangesAsync(_actor?.HttpContext?.RequestAborted ?? default);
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

}
