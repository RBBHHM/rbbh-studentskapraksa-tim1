using System.Data;
using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.DTO.Report;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using RBBH.ConnectedParties.DL.Entities.Report;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.BL.Services;

public partial class ReportService
{
    private const string FbaMonthlySource = "finance.monthly.fba";

    private sealed record FbaRegisterRow(string Type, bool IsResident, string? FbaId, string? Identifier,
        string? FinanceKey, string Name, string? Basis, bool? IsConnected, bool? SpecialRelationship,
        string? SpecialBasis, bool? NoFamily, bool? SpecialContract, bool? MalusClawback);

    private sealed record FbaMonthlyRow(FbaRegisterRow Register, string? BasisDescription, decimal Exposure, int? Dpd);
    private sealed record FbaMonthlySnapshot(DateTime Date, List<FbaMonthlyRow> Rows);

    public async Task<ReportDTO> GenerateFbaMonthlyAsync(int year, int month, string createdBy)
    {
        if (year < 2000 || year > DateTime.UtcNow.Year || month is < 1 or > 12)
            throw new BusinessRuleException(400, "report.invalid_period");
        var date = new DateTime(year, month, DateTime.DaysInMonth(year, month));
        if (date >= DateTime.UtcNow.Date)
            throw new BusinessRuleException(400, "report.invalid_period");
        if (!await CanReadDailyFinanceAsync())
            throw new BusinessRuleException(403, "errors.forbidden");

        var finance = _finance;
        var settings = _configuration?.GetSection("FinanceMonthly").Get<FinanceMonthlyOptions>();
        if (finance?.Enabled != true || settings is null || string.IsNullOrWhiteSpace(settings.ConnectionString))
            throw new BusinessRuleException(503, "finance.source_not_configured");

        var register = await ReadFbaRegistryAsync(date);
        if (register.Count == 0)
            throw new BusinessRuleException(409, "report.no_eligible_clients");

        var financeKeys = register.Select(row => row.FinanceKey!).ToArray();
        var financeRows = await finance.Read(year, month, financeKeys, Cancellation);
        var exposures = financeRows.ToDictionary(row => row.CustomerKey, StringComparer.Ordinal);
        if (financeKeys.Any(key => !exposures.ContainsKey(key)))
            throw new BusinessRuleException(503, "finance.incomplete_period");
        var dpd = await ReadFbaMonthlyDpdAsync(settings, date, register);

        var codebook = await _context.CodeLists.IgnoreQueryFilters().AsNoTracking()
            .Where(value => value.Definition!.Name.ToUpper() == "OSNOV_POVEZANOSTI")
            .Select(value => new { value.Kod, value.Naziv, value.Opis }).ToListAsync(Cancellation);
        var codes = codebook.GroupBy(value => value.Kod.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Opis, StringComparer.OrdinalIgnoreCase);
        var labels = codebook.GroupBy(value => value.Naziv.Trim(), StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Opis, StringComparer.OrdinalIgnoreCase);

        var rows = register.Select(row =>
        {
            var basis = row.Basis?.Trim() ?? "";
            if (!codes.TryGetValue(basis, out var description))
                labels.TryGetValue(basis, out description);
            return new FbaMonthlyRow(row, description, exposures[row.FinanceKey!].TotalExposure,
                dpd.GetValueOrDefault(row.FinanceKey!));
        }).ToList();

        var limits = await BuildExposureSnapshotAsync();
        var report = new Report
        {
            ReportType = "MONTHLY",
            ReportDate = date,
            DataSource = FbaMonthlySource,
            TotalClients = rows.Count,
            ClientsWithBreachedLimit = CountBankLimitBreaches(limits,
                rows.ToDictionary(row => (row.Register.Type, row.Register.FinanceKey!), row => row.Exposure)),
            TotalExposure = SnapshotTotal(rows.Select(row => new ExposureSnapshotRow { CurrentExposure = row.Exposure }).ToArray()),
            DataSnapshot = JsonSerializer.Serialize(new FbaMonthlySnapshot(date, rows)),
            CreatedAt = DateTime.UtcNow,
            CreatedBy = createdBy,
            IsActive = true
        };
        _context.Reports.Add(report);
        _context.AuditLogs.Add(Helpers.BusinessAudit.Create("Report", "GENERATE", createdBy, _actor,
            newValues: new { report.ReportType, report.ReportDate, report.DataSource, report.TotalClients, report.TotalExposure }));
        await _context.SaveChangesAsync(Cancellation);
        return MapReportToDto(report);
    }

    private async Task<List<FbaRegisterRow>> ReadFbaRegistryAsync(DateTime date)
    {
        var nextDay = date.AddDays(1);
        var legal = await _context.LegalEntities.AsNoTracking()
            .Where(person => person.IsActive && person.Status.ToUpper() == "VERIFIED" &&
                (!person.DateFrom.HasValue || person.DateFrom.Value < nextDay) &&
                (!person.DateTo.HasValue || person.DateTo.Value >= date))
            .Select(person => new FbaRegisterRow("PL", person.IsResident, person.FbaId, person.TaxNumber,
                person.Matbroj ?? person.MaticniBroj, person.Name, person.BasisOfConnection, person.ConnectedWithBank,
                null, null, null, null, null))
            .Take(MaximumFinanceRows + 1).ToListAsync(Cancellation);
        var individuals = await _context.Set<RelatedPerson>().AsNoTracking()
            .Where(person => person.IsActive && person.Status == RelatedPersonStatus.Verified &&
                (!person.DateFrom.HasValue || person.DateFrom.Value < nextDay) &&
                (!person.DateTo.HasValue || person.DateTo.Value >= date))
            .Select(person => new FbaRegisterRow("FL", person.Residency == ResidencyType.Resident, person.FBAId, person.JMBG,
                person.JMBG, person.FirstName + " " + person.LastName, person.RelationBasis, person.ConnectedWithBank,
                person.SpecialRelationshipWithBank, person.SpecialRelationBasis, person.DeclarationNoFamilyMembers,
                person.SpecialContract, person.MalusClawback))
            .Take(MaximumFinanceRows + 1).ToListAsync(Cancellation);
        if (legal.Count + individuals.Count > MaximumFinanceRows)
            throw new BusinessRuleException(503, "report.resource_limit");

        var rows = legal.Concat(individuals).Select(row =>
        {
            var key = row.FinanceKey?.Trim();
            var fbaId = row.FbaId?.Trim();
            if (!row.IsResident && string.IsNullOrWhiteSpace(key) && !string.IsNullOrWhiteSpace(fbaId))
                key = _configuration?[$"FinanceFba:NonResidentFinancialKeys:{row.Type}:{fbaId}"]?.Trim();
            return row with { FinanceKey = key, FbaId = row.IsResident ? null : fbaId, Identifier = row.Identifier?.Trim() };
        }).OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ThenBy(row => row.FinanceKey, StringComparer.Ordinal).ToList();

        if (rows.Any(row => string.IsNullOrWhiteSpace(row.FinanceKey) || row.FinanceKey.Length > 50
                || row.FinanceKey.Any(ch => ch is < '0' or > '9')
                || (!row.IsResident && string.IsNullOrWhiteSpace(row.FbaId))
                || ((row.IsResident || row.Type == "PL") && string.IsNullOrWhiteSpace(row.Identifier))) ||
            rows.GroupBy(row => row.FinanceKey, StringComparer.Ordinal).Any(group => group.Count() > 1))
            throw new BusinessRuleException(409, "finance.registry_reconciliation");

        return rows;
    }

    private async Task<Dictionary<string, int?>> ReadFbaMonthlyDpdAsync(FinanceMonthlyOptions settings, DateTime date,
        IReadOnlyList<FbaRegisterRow> register)
    {
        var result = new Dictionary<string, int?>(StringComparer.Ordinal);
        if (register.Count == 0) return result;
        try
        {
            var options = settings.ConnectionOptions();
            await using var connection = new SqlConnection(options.ConnectionString);
            await connection.OpenAsync(Cancellation);
            await using (var check = connection.CreateCommand())
            {
                check.CommandTimeout = 30;
                check.CommandText = """
                    SELECT CASE WHEN EXISTS (
                        SELECT 1 FROM defaults.dbo.KasnjenjaPL_Dnevna
                        WHERE Datum >= @date AND Datum < DATEADD(day, 1, @date)
                    ) THEN 1 ELSE 0 END;
                    """;
                check.Parameters.Add("@date", SqlDbType.Date).Value = date;
                if ((await check.ExecuteScalarAsync(Cancellation)) is not 1)
                    throw new BusinessRuleException(503, "finance.incomplete_period");
            }
            foreach (var batch in register.Chunk(500))
            {
                await using var command = connection.CreateCommand();
                command.CommandTimeout = 30;
                var values = new string[batch.Length];
                for (var i = 0; i < batch.Length; i++)
                {
                    var parameter = $"@customer{i}";
                    values[i] = $"('{batch[i].Type}', {parameter})";
                    command.Parameters.Add(parameter, SqlDbType.VarChar, 50).Value = batch[i].FinanceKey!;
                }
                command.Parameters.Add("@date", SqlDbType.Date).Value = date;
                command.CommandText = $"""
                    WITH Registar AS (
                        SELECT Vrsta, Klijent FROM (VALUES {string.Join(", ", values)}) AS v(Vrsta, Klijent)
                    )
                    SELECT r.Klijent, MAX(CASE WHEN r.Vrsta = 'FL' THEN d.Dani ELSE d.DaniPrag END)
                    FROM Registar AS r
                    LEFT JOIN defaults.dbo.KasnjenjaPL_Dnevna AS d
                      ON d.Matbroj = r.Klijent AND d.Datum >= @date AND d.Datum < DATEADD(day, 1, @date)
                    GROUP BY r.Klijent;
                    """;
                await using var reader = await command.ExecuteReaderAsync(Cancellation);
                while (await reader.ReadAsync(Cancellation))
                    result.Add(reader.GetString(0), reader.IsDBNull(1) ? null : reader.GetInt32(1));
            }
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException or InvalidCastException)
        {
            _logger.LogWarning("FBA monthly DPD source unavailable. ReportDate {ReportDate}, FailureType {FailureType}, SqlNumber {SqlNumber}",
                date, error.GetType().Name, (error as SqlException)?.Number);
            throw new BusinessRuleException(503, "finance.source_unavailable");
        }
        return result;
    }

    private static byte[] CreateFbaWorkbook(FbaMonthlySnapshot monthly)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(monthly.Date.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture));
        sheet.Style.Font.FontName = "Amalia";
        sheet.Cell(1, 1).Value = BackendMessages.Message("workbook.export.fba.title");
        sheet.Range(1, 1, 1, 5).Merge();
        sheet.Cell(2, 1).Value = monthly.Date;
        sheet.Range(2, 1, 2, 5).Merge().Style.DateFormat.Format = "dd.mm.yyyy.";
        var title = sheet.Range(1, 1, 2, 5);
        title.Style.Font.Bold = true;
        title.Style.Font.FontColor = XLColor.White;
        title.Style.Fill.BackgroundColor = XLColor.FromArgb(0x1F, 0x4E, 0x78);
        title.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Row(1).Height = 15;
        sheet.Row(2).Height = 16;
        string[] headers =
        [
            BackendMessages.Message("workbook.export.fba.row.number"), BackendMessages.Message("workbook.export.fba.id"),
            BackendMessages.Message("workbook.export.fba.identification.number"), BackendMessages.Message("workbook.export.fba.name"),
            BackendMessages.Message("workbook.export.limit.regulatory.reporting"),
            BackendMessages.Message("workbook.export.fba.connection.basis"), BackendMessages.Message("workbook.export.legal.connected.with.bank"),
            BackendMessages.Message("workbook.export.fba.special.relationship.with.bank"), BackendMessages.Message("workbook.export.fba.nkf"),
            BackendMessages.Message("workbook.export.fba.prokuristi"), BackendMessages.Message("workbook.export.fba.no.family.declaration"),
            BackendMessages.Message("workbook.export.fba.special.contract"), BackendMessages.Message("workbook.export.fba.dpd"),
            BackendMessages.Message("workbook.export.person.malus.clawback"), BackendMessages.Message("workbook.export.fba.references")
        ];
        for (var i = 0; i < headers.Length; i++)
            sheet.Cell(3, i + 1).Value = headers[i];
        var header = sheet.Range(3, 1, 3, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Fill.BackgroundColor = XLColor.FromArgb(0x2E, 0x62, 0x86);
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Alignment.WrapText = true;
        header.Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Row(3).Height = 54;
        double[] widths = [11, 17, 32, 30, 21, 50, 17, 14, 16, 17, 29, 12, 31, 16, 33];
        for (var i = 0; i < widths.Length; i++)
            sheet.Column(i + 1).Width = widths[i];
        static string Flag(bool? value) => value is null ? "" : value.Value ? "DA" : "NE";
        for (var index = 0; index < monthly.Rows.Count; index++)
        {
            var item = monthly.Rows[index];
            var person = item.Register;
            var row = index + 4;
            sheet.Cell(row, 1).Value = index + 1;
            sheet.Cell(row, 2).Value = person.FbaId ?? "";
            sheet.Cell(row, 3).Value = person.Identifier ?? "";
            sheet.Cell(row, 4).Value = person.Name;
            sheet.Cell(row, 5).Value = item.Exposure;
            sheet.Cell(row, 6).Value = person.Basis ?? "";
            sheet.Cell(row, 7).Value = Flag(person.IsConnected);
            sheet.Cell(row, 8).Value = Flag(person.SpecialRelationship);
            sheet.Cell(row, 9).Value = Flag(person.Type == "FL"
                ? string.Equals(person.SpecialBasis?.Trim(), "NKF", StringComparison.OrdinalIgnoreCase) : null);
            sheet.Cell(row, 10).Value = Flag(person.Type == "FL"
                ? string.Equals(person.SpecialBasis?.Trim(), "PROKURISTA", StringComparison.OrdinalIgnoreCase) : null);
            sheet.Cell(row, 11).Value = Flag(person.NoFamily);
            sheet.Cell(row, 12).Value = Flag(person.SpecialContract);
            if (item.Dpd is { } dpd) sheet.Cell(row, 13).Value = dpd;
            sheet.Cell(row, 14).Value = Flag(person.MalusClawback);
            sheet.Cell(row, 15).Value = item.BasisDescription ?? "";
        }
        if (monthly.Rows.Count > 0)
        {
            sheet.Range(4, 5, monthly.Rows.Count + 3, 5).Style.NumberFormat.Format = "#,##0.00";
            sheet.Range(4, 13, monthly.Rows.Count + 3, 13).Style.NumberFormat.Format = "0";
        }
        sheet.Range(3, 1, monthly.Rows.Count + 3, headers.Length).SetAutoFilter();
        sheet.SheetView.Freeze(3, 3);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }
}
