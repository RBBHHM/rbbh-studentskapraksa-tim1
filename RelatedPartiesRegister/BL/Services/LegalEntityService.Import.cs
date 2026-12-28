using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.DTO;
using RBBH.ConnectedParties.DL.DTO.LegalEntity;
using RBBH.ConnectedParties.DL.Entities.LegalEntity;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.Helpers.Excel;

namespace RBBH.ConnectedParties.BL.Services;

/// <summary>
/// Isolated workbook schema, import and field parsing. This is the same
/// LegalEntityService and DbContext, not a second database transaction.
/// </summary>
public partial class LegalEntityService
{
    private static readonly ExcelImportSchema.Column[] ImportColumns =
    [
        new("Naziv / Name", "Naziv", "Name"),
        new("Tip / Type", "Tip", "Type", "Rezidentnost", "Residency"),
        new("Porezni broj / Tax number", "Porezni broj", "Tax number"),
        new("FBA ID", "FBA ID"),
        new("Matični broj / Registration number", "Matbroj", "Matični broj", "Registration number"),
        new("Osnov povezanosti / Connection basis", "Osnov povezanosti", "Connection basis"),
        // Keep this output column for legacy workbooks; description is resolved from the codebook on read.
        new("Opis povezanosti / Connection description", "Opis povezanosti", "Connection description"),
        new("Povezano lice s Bankom / Related to the Bank", "Povezano lice s Bankom", "Pov. lice sa Bankom", "Povezano lice sa Bankom", "Related to the Bank"),
        new("Datum od / Date from", "Datum od", "Date from"),
        new("Datum do / Date to", "Datum do", "Date to")
    ];
    private static readonly ExcelImportSchema.Column[] V2Columns =
    [
        .. ImportColumns,
        new("Matični broj registracije", "Matični broj registracije", "Registration number"),
        new("GCC broj", "GCC broj", "GCC number"), new("GCC naziv", "GCC naziv", "GCC name"),
        new("Velika izloženost", "Velika izloženost", "Large exposure"),
        new("Status", "Status"), new("Kreirao", "Kreirao", "Created by"), new("Kreirano", "Kreirano", "Created at"),
        new("Izmijenio", "Izmijenio", "Modified by"), new("Izmijenjeno", "Izmijenjeno", "Modified at")
    ];

    private static readonly int[] TemplateOrder = [1, 2, 3, 4, 11, 12, 14, 6, 8, 9, 10];
    private static readonly ExcelImportSchema.Column[] TemplateColumns = TemplateOrder
        .Select(column => column == 11 ? new ExcelImportSchema.Column("Matbroj", "Matbroj", "Matični broj")
            : V2Columns[column - 1]).ToArray();

    internal static byte[] CreateImportTemplate(IReadOnlyDictionary<string, IReadOnlyList<string>> dropdowns) => RegistryExcelExporter.CreateTemplate(
        RegistryExcelExporter.LegalTitle, TemplateColumns.Select(column => column.AcceptedHeaders[0]).ToArray(), dropdowns, 3, 4, 5, 6);

    /// <inheritdoc />
    public async Task<ImportResultDTO> ImportFromExcelAsync(Stream stream, string createdBy)
    {
        using var wb = ExcelImportSchema.OpenWorkbook(stream);
        var ws = wb.Worksheets.First();
        var headerRow = ExcelImportSchema.FindRegistryHeaderRow(ws, RegistryExcelExporter.LegalTitle);
        var lastRow = ws.LastRowUsed()?.RowNumber() ?? 1;

        var result = new ImportResultDTO();
        var columnCount = ws.LastColumnUsed()?.ColumnNumber();
        var exportOrder = columnCount == RegistryExportOrder.LegalColumnsWithRegistration.Count
            ? RegistryExportOrder.LegalColumnsWithRegistration : RegistryExportOrder.LegalColumns;
        var isGroupedExport = columnCount == exportOrder.Count;
        var isTemplate = columnCount == TemplateColumns.Length;
        var isV2 = columnCount == V2Columns.Length || isGroupedExport || isTemplate;
        var columns = isTemplate ? TemplateColumns : isV2 ? V2Columns : ImportColumns;
        if (isGroupedExport)
        {
            ExcelImportSchema.Column[] originalColumns = [.. V2Columns,
                new("Verifikovao", "Verifikovao", "Verified by"), new("Verifikovano", "Verifikovano", "Verified at")];
            columns = exportOrder.Select(column => originalColumns[column - 1]).ToArray();
        }
        var hasRegistrationColumn = isV2 && (!isGroupedExport || exportOrder.Contains(11));
        int Column(int original) => isGroupedExport || isTemplate
            ? RegistryExportOrder.Position(isTemplate ? TemplateOrder : exportOrder, original)
            : original;
        var schemaErrors = ExcelImportSchema.Validate(ws, columns, headerRow);
        if (schemaErrors.Count > 0)
        {
            result.Failed = Math.Max(lastRow - headerRow, 1);
            result.Errors.AddRange(schemaErrors);
            return result;
        }
        var candidates = new List<(int Row, CreateLegalEntityDTO Dto)>();
        for (int row = headerRow + 1; row <= lastRow; row++)
        {
            _actor?.HttpContext?.RequestAborted.ThrowIfCancellationRequested();
            try
            {
                var name           = ExcelImportSchema.CellText(ws.Cell(row, Column(1)));
                var tipStr         = ExcelImportSchema.CellText(ws.Cell(row, Column(2)));
                var taxNumber      = ExcelImportSchema.IdentifierText(ws.Cell(row, Column(3)));
                var fbaId          = ExcelImportSchema.IdentifierText(ws.Cell(row, Column(4)));
                var matbroj        = isTemplate ? string.Empty : ExcelImportSchema.IdentifierText(ws.Cell(row, Column(5)));
                var basisOfConn    = ExcelImportSchema.CellText(ws.Cell(row, Column(6)));
                var connBankStr    = ExcelImportSchema.CellText(ws.Cell(row, Column(8)));
                var dateFromStr    = ExcelImportSchema.CellText(ws.Cell(row, Column(9)));
                var dateToStr      = ExcelImportSchema.CellText(ws.Cell(row, Column(10)));

                if (ws.Row(row).Cells(1, columns.Length).All(cell => string.IsNullOrWhiteSpace(cell.GetString())))
                    continue; // Ignore only entirely empty rows, never an incomplete record.

                var issues = new WorkbookRowValidation(result, row);

                var isResident = tipStr.Equals("Rezident", StringComparison.OrdinalIgnoreCase) ||
                    tipStr.Equals("Resident", StringComparison.OrdinalIgnoreCase);
                var isNonResident = tipStr.Equals("Nerezident", StringComparison.OrdinalIgnoreCase) ||
                    tipStr.Equals("Non-resident", StringComparison.OrdinalIgnoreCase) ||
                    tipStr.Equals("Nonresident", StringComparison.OrdinalIgnoreCase);
                if (!isResident && !isNonResident)
                    issues.Add("residency", BackendMessages.Message("validation.registry.legal.residency.import"));

                bool? connectedWithBank = connBankStr.Equals("DA", StringComparison.OrdinalIgnoreCase) ? true
                    : connBankStr.Equals("YES", StringComparison.OrdinalIgnoreCase) ? true
                    : connBankStr.Equals("NE", StringComparison.OrdinalIgnoreCase) ? false
                    : connBankStr.Equals("NO", StringComparison.OrdinalIgnoreCase) ? false
                    : null;

                DateTime? dateFrom = issues.Read("dateFrom", () => ExcelImportSchema.ParseOptionalDate(dateFromStr, "Datum od"));
                DateTime? dateTo   = issues.Read("dateTo", () => ExcelImportSchema.ParseOptionalDate(dateToStr, "Datum do"));

                var registrationNumber = hasRegistrationColumn ? ExcelImportSchema.IdentifierText(ws.Cell(row, Column(11))) : null;
                var dto = new CreateLegalEntityDTO
                {
                    IsResident         = isResident,
                    TaxNumber          = string.IsNullOrWhiteSpace(taxNumber) ? null : taxNumber,
                    FbaId              = string.IsNullOrWhiteSpace(fbaId) ? null : fbaId,
                    Name               = name,
                    Matbroj            = string.IsNullOrWhiteSpace(matbroj) ? null : matbroj,
                    BasisOfConnection  = basisOfConn,
                    ConnectedWithBank  = connectedWithBank,
                    DateFrom           = dateFrom,
                    DateTo             = dateTo,
                    MaticniBroj = string.IsNullOrWhiteSpace(registrationNumber) ? null : registrationNumber,
                    GccNumber = isV2 ? ExcelImportSchema.CellText(ws.Cell(row, Column(12))) : null,
                    IsLargeExposure = isV2 ? issues.Read("isLargeExposure", () => ParseExposure(ExcelImportSchema.CellText(ws.Cell(row, Column(14))))) : null
                };
                ValidateCreateDto(dto, issues.Check, isResident || isNonResident,
                    string.IsNullOrWhiteSpace(dateFromStr) || dateFrom.HasValue);
                try { ValidateGccNumber(dto.GccNumber); }
                catch (BusinessRuleException exception)
                {
                    issues.Add("gccNumber", exception.Message, exception.Code);
                }
                if (!issues.Reject())
                    candidates.Add((row, dto));
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException and not BusinessRuleException)
            {
                result.Failed++;
                result.Errors.Add(BackendMessages.Message("workbook.row.unreadable", row));
                result.Details.Add(new(row, "row", "import.invalid_row", BackendMessages.Message("workbook.row.invalid.values")));
                _logger.LogWarning("Legal import row could not be read. Row {Row}. FailureType {FailureType}", row, exception.GetType().Name);
            }
        }

        if (candidates.Count == 0) return result;

        var choices = await Helpers.CodebookChoices.Load(_context, _actor?.HttpContext?.RequestAborted ?? default, "OSNOV_POVEZANOSTI");
        // Only relevant identifiers are needed on SQL Server. Keep inactive rows and
        // the exact existing .NET duplicate comparer; SQL is a candidate prefilter.
        var usedTaxNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedFbaIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cancellation = _actor?.HttpContext?.RequestAborted ?? default;
        var source = _context.LegalEntities.IgnoreQueryFilters().AsNoTracking();
        if (_context.Database.IsSqlServer())
            source = ImportIdentifierLookup(source,
                candidates.Where(item => item.Dto.IsResident).Select(item => item.Dto.TaxNumber!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
                candidates.Where(item => !item.Dto.IsResident).Select(item => item.Dto.FbaId!).Distinct(StringComparer.OrdinalIgnoreCase).ToArray());
        await foreach (var item in source.Where(entity => entity.TaxNumber != null || entity.FbaId != null)
            .Select(entity => new { entity.TaxNumber, entity.FbaId })
            .AsAsyncEnumerable().WithCancellation(cancellation))
        {
            if (!string.IsNullOrEmpty(item.TaxNumber)) usedTaxNumbers.Add(item.TaxNumber);
            if (!string.IsNullOrEmpty(item.FbaId)) usedFbaIds.Add(item.FbaId);
        }

        // A successful, validated GCC lookup is reusable only within this import.
        // Never cache failed lookups or row-specific validation results.
        var gccByNumber = new Dictionary<string, BankGroup>(StringComparer.Ordinal);
        var customerByIdentifier = new Dictionary<(string Identifier, bool ByMatbroj), BankCustomer>();
        foreach (var (row, dto) in candidates)
        {
            cancellation.ThrowIfCancellationRequested();
            var issues = new WorkbookRowValidation(result, row);
            issues.Check("basisOfConnection", () => choices.Check("OSNOV_POVEZANOSTI", dto.BasisOfConnection, "basisOfConnection"));
            var identifier = dto.IsResident ? dto.TaxNumber! : dto.FbaId!;
            var identifiers = dto.IsResident ? usedTaxNumbers : usedFbaIds;
            if (identifiers.Contains(identifier))
                issues.Add(dto.IsResident ? "taxNumber" : "fbaId", dto.IsResident
                    ? BackendMessages.Message("validation.registry.legal.tax.duplicate")
                    : BackendMessages.Message("validation.registry.legal.fba.duplicate"));

            if (issues.Reject()) continue;

            BankGroup? gcc = null;
            try
            {
                if (dto.GccNumber is not null && gccByNumber.TryGetValue(dto.GccNumber, out var cached))
                    gcc = cached;
                else
                {
                    gcc = await ResolveGcc(dto.GccNumber);
                    if (gcc is not null) gccByNumber.Add(gcc.Number, gcc);
                }
            }
            catch (BusinessRuleException exception) when (exception.Status < 500)
            {
                issues.Add("gccNumber", exception.Message, exception.Code);
            }

            BankCustomer? bankCustomer = null;
            try
            {
                bankCustomer = await ValidateBankCustomer(dto.IsResident, dto.TaxNumber, dto.MaticniBroj, dto.Name,
                    requireResidentMatch: dto.IsResident, importCustomers: customerByIdentifier);
            }
            catch (BusinessRuleException exception) when (exception.Status < 500)
            {
                var field = exception.Code switch
                {
                    "registry.bank_customer_not_found" => "maticniBroj",
                    "registry.bank_tax_mismatch" or "registry.bank_tax_not_found" => "taxNumber",
                    _ => "name"
                };
                issues.Add(field, exception.Message, exception.Code);
            }
            if (issues.Reject()) continue;

            var entity = new LegalEntity
            {
                IsResident = dto.IsResident,
                TaxNumber = dto.IsResident ? dto.TaxNumber : null,
                FbaId = dto.IsResident ? null : dto.FbaId,
                Name = dto.Name,
                Matbroj = ResolveRegistrationNumber(bankCustomer, dto.Matbroj),
                MaticniBroj = ResolveRegistrationNumber(bankCustomer, dto.MaticniBroj),
                GccNumber = gcc?.Number, GccName = gcc?.Name, IsLargeExposure = dto.IsLargeExposure ?? false,
                BasisOfConnection = dto.BasisOfConnection,
                ConnectedWithBank = dto.ConnectedWithBank,
                DateFrom = dto.DateFrom,
                DateTo = dto.DateTo,
                Status             = "Draft",
                IsActive           = true,
                CreatedAt          = DateTime.UtcNow,
                CreatedBy          = createdBy
            };

            _context.LegalEntities.Add(entity);
            identifiers.Add(identifier);
            result.Imported++;
        }

        if (result.Imported > 0)
        {
            _context.AuditLogs.Add(Helpers.BusinessAudit.Create("LegalEntity", "IMPORT", createdBy, _actor, newValues: new { result.Imported, result.Failed }));
            await _context.SaveChangesAsync(_actor?.HttpContext?.RequestAborted ?? default);
        }

        return result;
    }

    private static bool? ParseExposure(string value) => string.IsNullOrWhiteSpace(value) ? null
        : value.Equals("DA", StringComparison.OrdinalIgnoreCase) || value.Equals("YES", StringComparison.OrdinalIgnoreCase) ? true
        : value.Equals("NE", StringComparison.OrdinalIgnoreCase) || value.Equals("NO", StringComparison.OrdinalIgnoreCase) ? false
        : throw new ValidationException("isLargeExposure", BackendMessages.Message("validation.registry.exposure.import"));


    internal static IQueryable<LegalEntity> ImportIdentifierLookup(IQueryable<LegalEntity> source, string[] taxNumbers, string[] fbaIds)
    {
        if (taxNumbers.Length == 0 && fbaIds.Length == 0) return source.Where(_ => false);
        // Nonstandard legacy identifiers retain the original full lookup. For ASCII
        // candidates include unusual stored values too, then compare exactly in .NET.
        if (taxNumbers.Concat(fbaIds).Any(value => value.Any(ch => !char.IsAsciiLetterOrDigit(ch))))
            return source;

        const string insensitive = "Latin1_General_100_CI_AS";
        const string binary = "Latin1_General_100_BIN2";
        const string unusual = "%[^0-9A-Za-z]%";
        return source.Where(entity =>
            (entity.TaxNumber != null && (taxNumbers.Contains(EF.Functions.Collate(entity.TaxNumber, insensitive)) ||
                EF.Functions.Like(EF.Functions.Collate(entity.TaxNumber, binary), unusual))) ||
            (entity.FbaId != null && (fbaIds.Contains(EF.Functions.Collate(entity.FbaId, insensitive)) ||
                EF.Functions.Like(EF.Functions.Collate(entity.FbaId, binary), unusual))));
    }

}
