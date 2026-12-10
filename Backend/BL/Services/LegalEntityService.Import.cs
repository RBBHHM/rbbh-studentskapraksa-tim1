using System.Globalization;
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
        new("Povezano lice s Bankom / Related to the Bank", "Pov. lice sa Bankom", "Povezano lice s Bankom", "Related to the Bank"),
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
        var choices = await Helpers.CodebookChoices.Load(_context, _actor?.HttpContext?.RequestAborted ?? default, "OSNOV_POVEZANOSTI");
        // Stream just the identifiers in one SQL query instead of materializing
        // two complete lists with two round-trips. Keep inactive rows included
        // so historical identifiers cannot be silently reused.
        var usedTaxNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var usedFbaIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cancellation = _actor?.HttpContext?.RequestAborted ?? default;
        await foreach (var item in _context.LegalEntities.IgnoreQueryFilters().AsNoTracking()
            .Where(entity => entity.TaxNumber != null || entity.FbaId != null)
            .Select(entity => new { entity.TaxNumber, entity.FbaId })
            .AsAsyncEnumerable().WithCancellation(cancellation))
        {
            if (!string.IsNullOrEmpty(item.TaxNumber)) usedTaxNumbers.Add(item.TaxNumber);
            if (!string.IsNullOrEmpty(item.FbaId)) usedFbaIds.Add(item.FbaId);
        }

        for (int row = headerRow + 1; row <= lastRow; row++)
        {
            _actor?.HttpContext?.RequestAborted.ThrowIfCancellationRequested();
            try
            {
                var name           = ExcelImportSchema.CellText(ws.Cell(row, Column(1)));
                var tipStr         = ExcelImportSchema.CellText(ws.Cell(row, Column(2)));
                var taxNumber      = ExcelImportSchema.CellText(ws.Cell(row, Column(3)));
                var fbaId          = ExcelImportSchema.CellText(ws.Cell(row, Column(4)));
                var matbroj        = isTemplate ? string.Empty : ExcelImportSchema.CellText(ws.Cell(row, Column(5)));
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

                if (connectedWithBank is null)
                    issues.Add("connectedWithBank", BackendMessages.Message("validation.registry.bank.relation.import"));

                DateTime? dateFrom = issues.Read("dateFrom", () => ParseOptionalDate(dateFromStr, "Datum od"));
                DateTime? dateTo   = issues.Read("dateTo", () => ParseOptionalDate(dateToStr, "Datum do"));

                var dto = new CreateLegalEntityDTO
                {
                    IsResident         = isResident,
                    TaxNumber          = isResident && !string.IsNullOrWhiteSpace(taxNumber) ? taxNumber : null,
                    FbaId              = !isResident && !string.IsNullOrWhiteSpace(fbaId) ? fbaId : null,
                    Name               = name,
                    Matbroj            = string.IsNullOrWhiteSpace(matbroj) ? null : matbroj,
                    BasisOfConnection  = basisOfConn,
                    ConnectedWithBank  = connectedWithBank,
                    DateFrom           = dateFrom,
                    DateTo             = dateTo,
                    MaticniBroj = hasRegistrationColumn ? ExcelImportSchema.CellText(ws.Cell(row, Column(11))) : null,
                    GccNumber = isV2 ? ExcelImportSchema.CellText(ws.Cell(row, Column(12))) : null,
                    IsLargeExposure = isV2 ? issues.Read("isLargeExposure", () => ParseExposure(ExcelImportSchema.CellText(ws.Cell(row, Column(14))))) : null
                };
                ValidateCreateDto(dto, issues.Check, isResident || isNonResident,
                    string.IsNullOrWhiteSpace(dateFromStr) || dateFrom.HasValue);
                issues.Check("basisOfConnection", () => choices.Check("OSNOV_POVEZANOSTI", dto.BasisOfConnection, "basisOfConnection"));
                var identifier = isResident ? taxNumber : fbaId;
                var identifiers = isResident ? usedTaxNumbers : usedFbaIds;
                if ((isResident || isNonResident) && identifiers.Contains(identifier))
                    issues.Add(isResident ? "taxNumber" : "fbaId", isResident
                        ? BackendMessages.Message("validation.registry.legal.tax.duplicate")
                        : BackendMessages.Message("validation.registry.legal.fba.duplicate"));

                try { ValidateGccNumber(dto.GccNumber); }
                catch (BusinessRuleException exception)
                {
                    issues.Add("gccNumber", exception.Message, exception.Code);
                }

                // Resolve bank references only after the row passes local checks.
                if (issues.Reject()) continue;

                BankGroup? gcc = null;
                try { gcc = await ResolveGcc(dto.GccNumber); }
                catch (BusinessRuleException exception) when (exception.Status < 500)
                {
                    issues.Add("gccNumber", exception.Message, exception.Code);
                }

                BankCustomer? bankCustomer = null;
                try { bankCustomer = await ValidateBankCustomer(dto.IsResident, dto.TaxNumber, dto.MaticniBroj, dto.Name); }
                catch (BusinessRuleException exception) when (exception.Status < 500)
                {
                    var field = exception.Code switch
                    {
                        "registry.bank_customer_not_found" => "maticniBroj",
                        "registry.bank_tax_mismatch" => "taxNumber",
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
            catch (ValidationException exception)
            {
                result.Failed++;
                result.Errors.Add(BackendMessages.Message("workbook.row.error", row, exception.ErrorMessage));
                result.Details.Add(new(row, exception.Field ?? "row", "validation.invalid", exception.ErrorMessage));
            }
            catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException and not BusinessRuleException)
            {
                result.Failed++;
                result.Errors.Add(BackendMessages.Message("workbook.row.unreadable", row));
                result.Details.Add(new(row, "row", "import.invalid_row", BackendMessages.Message("workbook.row.invalid.values")));
                _logger.LogWarning("Legal import row could not be read. Row {Row}. FailureType {FailureType}", row, exception.GetType().Name);
            }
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

    private static DateTime? ParseOptionalDate(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (!value.All(char.IsDigit) &&
            (DateTime.TryParse(value, CultureInfo.GetCultureInfo("bs-BA"), DateTimeStyles.None, out var date) ||
             DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)))
            return date;
        throw new ValidationException(BackendMessages.Message("workbook.column.date.invalid", field));
    }

}
