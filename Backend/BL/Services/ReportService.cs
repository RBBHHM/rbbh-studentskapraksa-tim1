using ClosedXML.Excel;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.Report;
using RBBH.ConnectedParties.DL.Entities.Report;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.Helpers.Excel;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Authorization;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.BL.Services;

public class ReportService : IReportService
{
    private readonly ConnectedPartiesDbContext _context;
    private readonly ILogger<ReportService> _logger;
    private readonly IHttpContextAccessor? _actor;
    private readonly IFinanceMonthlySource? _finance;
    private readonly IConfiguration? _configuration;
    private readonly IAuthorizationService? _authorization;
    private CancellationToken Cancellation => _actor?.HttpContext?.RequestAborted ?? default;

    public ReportService(ConnectedPartiesDbContext context, ILogger<ReportService> logger, IHttpContextAccessor? actor = null, IFinanceMonthlySource? finance = null, IConfiguration? configuration = null, IAuthorizationService? authorization = null)
    {
        _context = context;
        _logger = logger; _actor = actor; _finance = finance; _configuration = configuration; _authorization = authorization;
    }

    public async Task<ReportDTO> GenerateDailyReportAsync(string createdBy)
    {
        var today = DateTime.UtcNow.Date;
        var snapshot = await BuildExposureSnapshotAsync();
        var daily = await ReadDailyFinanceAsync();
        var totalExposure = daily is null ? SnapshotTotal(snapshot) : SnapshotTotal(daily.Parties.Select(row => new ExposureSnapshotRow
        {
            CurrentExposure = row.Balance + row.OffBalance,
            BalanceExposure = row.Balance,
            OffBalanceExposure = row.OffBalance
        }).ToArray());
        var dailyTotals = daily?.Parties
            .GroupBy(row => (row.Type, row.Customer))
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Balance + row.OffBalance));
        var breached = dailyTotals is null
            ? snapshot.Count(row => row.IsLimitBreached)
            : snapshot.Where(row => row.Currency == "BAM" && !string.IsNullOrWhiteSpace(row.Matbroj))
                .GroupBy(row => row.Matbroj!.Trim(), StringComparer.Ordinal)
                .Count(group => group.Count() == 1 && dailyTotals.TryGetValue(("PL", group.Key), out var total)
                    && total > group.Single().ExposureLimit);

        var report = new Report
        {
            ReportType = "DAILY",
            ReportDate = daily?.Date ?? today,
            TotalClients = dailyTotals?.Count ?? snapshot.Count,
            ClientsWithBreachedLimit = breached,
            TotalExposure = totalExposure,
            DataSnapshot = daily is null ? JsonSerializer.Serialize(snapshot) : JsonSerializer.Serialize(daily),
            DataSource = daily is null ? "local.clientlimits" : DailyFinanceSource,
            CreatedBy = createdBy,
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        };

        _context.Reports.Add(report);
        _context.AuditLogs.Add(Helpers.BusinessAudit.Create("Report", "GENERATE", createdBy, _actor,
            newValues: new { report.ReportType, report.ReportDate, report.DataSource, report.TotalClients, report.TotalExposure }));
        await _context.SaveChangesAsync(Cancellation);

        return MapReportToDto(report);
    }

    public async Task<ReportDTO> GenerateMonthlyReportAsync(int year, int month, string createdBy)
    {
        if (year < 2000 || year > DateTime.UtcNow.Year) throw new ValidationException("year", BackendMessages.Message("errors.report.year.invalid"));
        if (month is < 1 or > 12) throw new ValidationException("month", BackendMessages.Message("errors.report.month.range"));
        var reportDate = new DateTime(year, month, 1);
        var snapshot = await BuildExposureSnapshotAsync(year, month);

        var report = new Report
        {
            ReportType = "MONTHLY",
            ReportDate = reportDate,
            TotalClients = snapshot.Count,
            ClientsWithBreachedLimit = snapshot.Count(s => s.IsLimitBreached),
            TotalExposure = SnapshotTotal(snapshot),
            DataSnapshot = JsonSerializer.Serialize(snapshot),
            DataSource = _finance?.Enabled == true ? "finance.monthlyhistory" : "local.clientlimits",
            CreatedBy = createdBy,
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        };

        _context.Reports.Add(report);
        _context.AuditLogs.Add(Helpers.BusinessAudit.Create("Report", "GENERATE", createdBy, _actor,
            newValues: new { report.ReportType, report.ReportDate, report.DataSource, report.TotalClients, report.TotalExposure }));
        await _context.SaveChangesAsync(Cancellation);

        return MapReportToDto(report);
    }

    public Task<ReportListDTO> GetDailyReportsAsync(int page, int pageSize) =>
        ListReportsAsync("DAILY", page, pageSize);

    public Task<ReportListDTO> GetMonthlyReportsAsync(int page, int pageSize) =>
        ListReportsAsync("MONTHLY", page, pageSize);

    // Both report lists use identical filtering, stable ordering and bounded
    // pagination; centralizing their read path avoids diverging contracts.
    private async Task<ReportListDTO> ListReportsAsync(string reportType, int page, int pageSize)
    {
        page = Math.Clamp(page, 1, 1_000_000);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var query = _context.Reports.AsNoTracking()
            .Where(r => r.ReportType == reportType)
            .OrderByDescending(r => r.ReportDate).ThenByDescending(r => r.CreatedAt).ThenBy(r => r.Id);

        var items = await query
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(ReportDtoProjection)
            .ToListAsync(Cancellation);
        var total = page == 1 && items.Count < pageSize ? items.Count : await query.CountAsync(Cancellation);

        return new ReportListDTO { Items = items, Total = total, Page = page, PageSize = pageSize };
    }

    public async Task<byte[]> ExportClientByIdAsync(string identifier)
    {
        if (string.IsNullOrWhiteSpace(identifier) || identifier.Length > 50)
            throw new ValidationException("identifier", BackendMessages.Message("validation.report.identifier.required"));

        var id = identifier.Trim().ToLower();

        // Pronađi pravno lice po matičnom broju, poreznom broju ili FBA ID-u
        var legalEntity = await _context.LegalEntities.AsNoTracking()
            .Where(e => e.IsActive &&
                ((e.TaxNumber != null && e.TaxNumber.ToLower() == id) ||
                 (e.FbaId != null && e.FbaId.ToLower() == id) ||
                 (e.Matbroj != null && e.Matbroj.ToLower() == id) ||
                 (e.MaticniBroj != null && e.MaticniBroj.ToLower() == id)))
            .FirstOrDefaultAsync();

        if (legalEntity is null)
            throw new ValidationException("identifier",
                BackendMessages.Message("validation.report.legal.missing", identifier.Trim()));

        var rows = await GetLimitExportRowsAsync(legalEntity.Id);

        if (rows.Count == 0)
            throw new ValidationException("identifier",
                BackendMessages.Message("validation.report.limits.missing", legalEntity.Name));

        return BuildLimitsExcel(rows);
    }

    public async Task<byte[]> ExportAllClientsWithLimitsAsync()
    {
        var rows = await GetLimitExportRowsAsync(legalEntityId: null);
        return BuildLimitsExcel(rows);
    }

    public async Task<byte[]> ExportGeneratedReportAsync(long reportId)
    {
        var report = await _context.Reports.AsNoTracking().FirstOrDefaultAsync(item => item.Id == reportId && item.IsActive)
            ?? throw new ValidationException("reportId", BackendMessages.Message("validation.report.missing"));
        if (report.DataSource == DailyFinanceSource)
        {
            if (!await CanReadDailyFinanceAsync())
                throw new BusinessRuleException(403, "errors.forbidden");
            var daily = JsonSerializer.Deserialize<DailyFinanceSnapshot>(report.DataSnapshot ?? "")
                ?? throw new BusinessRuleException(503, "finance.incomplete_period");
            return CreateDailyFinanceWorkbook(daily);
        }
        if (report.DataSource == LegacyDailyPreviewSource)
        {
            var legacy = JsonSerializer.Deserialize<LegacyDailyReportSnapshot>(report.DataSnapshot ?? "")
                ?? throw new BusinessRuleException(503, "finance.incomplete_period");
            var title = BackendMessages.Message("workbook.report.title", BackendMessages.Message("labels.report.daily"), report.ReportDate);
            return GenerateExposureExcel(legacy.LocalRows, false, title);
        }
        var snapshot = string.IsNullOrWhiteSpace(report.DataSnapshot)
            ? []
            : JsonSerializer.Deserialize<List<ExposureSnapshotRow>>(report.DataSnapshot) ?? [];
        return GenerateExposureExcel(snapshot, report.DataSource == "finance.monthlyhistory", BackendMessages.Message("workbook.report.title", BackendMessages.Message(report.ReportType == "DAILY" ? "labels.report.daily" : "labels.report.monthly"), report.ReportDate));
    }

    // ─── Privatne metode ────────────────────────────────────────────────────

    private async Task<List<ExposureSnapshotRow>> BuildExposureSnapshotAsync(int? year = null, int? month = null)
    {
        var financeEnabled = year.HasValue && month.HasValue && _finance?.Enabled == true;
        var candidates = _context.Limiti.AsNoTracking();
        if (!financeEnabled)
            candidates = candidates.Where(row => row.TipLimita == DL.Entities.Limiti.Limit.LegacyExposureType);
        var rowsWithLegacyPreference = candidates.Where(limit =>
            limit.TipLimita == DL.Entities.Limiti.Limit.LegacyExposureType ||
            !candidates.Any(other => other.LegalEntityId == limit.LegalEntityId &&
                other.TipLimita == DL.Entities.Limiti.Limit.LegacyExposureType));
        var selected = await (from limit in rowsWithLegacyPreference
            join entity in _context.LegalEntities.AsNoTracking() on limit.LegalEntityId equals entity.Id
            orderby entity.Name, entity.Id
            select new { Metadata = limit.TipLimita == DL.Entities.Limiti.Limit.LegacyExposureType ? limit.Komentar : null,
            Row = new ExposureSnapshotRow { Naziv = entity.Name, Matbroj = entity.Matbroj ?? entity.MaticniBroj,
                GccNumber = entity.GccNumber, GccName = entity.GccName, IsLargeExposure = entity.IsLargeExposure,
                ExposureLimit = limit.OdobreniLimit ?? 0,
                CurrentExposure = limit.TipLimita == DL.Entities.Limiti.Limit.LegacyExposureType
                    ? limit.MaksimalnaOcekivanaUtilizacija ?? 0 : 0,
                Currency = "BAM",
                IsLimitBreached = limit.TipLimita == DL.Entities.Limiti.Limit.LegacyExposureType &&
                    (limit.MaksimalnaOcekivanaUtilizacija ?? 0) > (limit.OdobreniLimit ?? 0),
                RegulatoryCapital = limit.Capital == null ? 0 : limit.Capital.RegulatoryCapital,
                CoreCapital = limit.Capital == null ? 0 : limit.Capital.CoreCapital,
                CreatedBy = limit.CreatedBy } }).Take(20_001).ToListAsync(Cancellation);
        var rows = selected.Select(item => ApplyLegacyExposure(item.Row, item.Metadata)).OfType<ExposureSnapshotRow>().ToList();
        if (rows.Count > 20_000) throw new BusinessRuleException(503, "report.resource_limit");
        if (year.HasValue && month.HasValue && _finance?.Enabled == true)
        {
            foreach (var row in rows)
                row.Matbroj = row.Matbroj?.Trim();
            if (rows.Any(row => string.IsNullOrWhiteSpace(row.Matbroj) || row.Currency != "BAM") || rows.GroupBy(row => row.Matbroj).Any(group => group.Count() > 1))
                throw new BusinessRuleException(409, "finance.registry_reconciliation");
            var exposures = await _finance.Read(year.Value, month.Value, rows.Select(row => row.Matbroj!).ToArray(), Cancellation);
            var map = exposures.ToDictionary(row => row.CustomerKey, StringComparer.Ordinal);
            if (rows.Any(row => !map.ContainsKey(row.Matbroj!))) throw new BusinessRuleException(503, "finance.incomplete_period");
            var date = new DateTime(year.Value, month.Value, DateTime.DaysInMonth(year.Value, month.Value));
            var capital = await CapitalHistory.AsOf(_context, date, Cancellation);
            if (rows.Count > 0 && capital is null) throw new BusinessRuleException(409, "finance.capital_missing");
            foreach (var row in rows)
            {
                var exposure = map[row.Matbroj!];
                row.BalanceExposure = exposure.BalanceExposure;
                row.OffBalanceExposure = exposure.OffBalanceExposure;
                row.CurrentExposure = exposure.TotalExposure;
                row.IsLimitBreached = row.CurrentExposure > row.ExposureLimit;
                row.RegulatoryCapital = capital!.RegulatoryCapital; row.CoreCapital = capital.CoreCapital;
            }
        }
        return rows;
    }


    private const string DailyFinanceSource = "finance.daily.analitika";
    private const string LegacyDailyPreviewSource = "local.clientlimits+finance.daily_preview";

    private sealed record LegacyDailyReportSnapshot(List<ExposureSnapshotRow> LocalRows);
    private sealed record DailyFinanceSnapshot(DateTime Date, int RegistryClients, List<DailyPartyAmount> Parties);
    private sealed record DailyPartyAmount(string Type, string Customer, string Name, string Party, decimal Balance, decimal OffBalance, decimal? Wcv);
    private sealed record DailyFinanceKey(string Type, string Customer, string Name);

    private async Task<bool> CanReadDailyFinanceAsync()
    {
        var user = _actor?.HttpContext?.User;
        return user is not null && _authorization is not null
            && (await _authorization.AuthorizeAsync(user, ApplicationPolicies.LegalPersonsRead)).Succeeded
            && (await _authorization.AuthorizeAsync(user, ApplicationPolicies.PhysicalPersonsRead)).Succeeded;
    }

    private async Task<DailyFinanceSnapshot?> ReadDailyFinanceAsync()
    {
        var dailyEnabled = _configuration?["FinanceDaily:Enabled"];
        if (string.IsNullOrEmpty(dailyEnabled) || string.Equals(dailyEnabled, "false", StringComparison.OrdinalIgnoreCase))
            return null;
        if (!string.Equals(dailyEnabled, "true", StringComparison.OrdinalIgnoreCase))
            throw new BusinessRuleException(503, "finance.source_unavailable");
        if (!await CanReadDailyFinanceAsync())
            throw new BusinessRuleException(403, "errors.forbidden");

        var connectionString = _configuration?["FinanceMonthly:ConnectionString"];
        if (string.IsNullOrWhiteSpace(connectionString) || _configuration?["FinanceMonthly:Currency"] != "BAM" ||
            !DateTime.TryParseExact(_configuration?["FinanceDaily:ReportDate"], "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ||
            date.Year < 2000 || date >= DateTime.UtcNow.Date)
            throw new BusinessRuleException(503, "finance.source_unavailable");

        const int maximumRows = 20_000;
        var legal = await _context.LegalEntities.AsNoTracking()
            .Where(person => person.IsActive && person.Status.ToUpper() == "VERIFIED")
            .Where(person => (!person.DateFrom.HasValue || person.DateFrom.Value < date.AddDays(1)) && (!person.DateTo.HasValue || person.DateTo.Value >= date))
            .Select(person => new { Key = person.Matbroj ?? person.MaticniBroj, person.Name }).Take(maximumRows + 1).ToListAsync(Cancellation);
        var individuals = await _context.Set<RelatedPerson>().AsNoTracking()
            .Where(person => person.IsActive && person.Status == RelatedPersonStatus.Verified)
            .Where(person => (!person.DateFrom.HasValue || person.DateFrom.Value < date.AddDays(1)) && (!person.DateTo.HasValue || person.DateTo.Value >= date))
            .Select(person => new { Key = person.JMBG, Name = person.FirstName + " " + person.LastName }).Take(maximumRows + 1).ToListAsync(Cancellation);
        if (legal.Count + individuals.Count > maximumRows)
            throw new BusinessRuleException(503, "report.resource_limit");

        var keys = legal.Select(person => new DailyFinanceKey("PL", person.Key?.Trim() ?? "", person.Name))
            .Concat(individuals.Select(person => new DailyFinanceKey("FL", person.Key?.Trim() ?? "", person.Name.Trim())))
            .Distinct()
            .OrderBy(key => key.Type, StringComparer.Ordinal).ThenBy(key => key.Customer, StringComparer.Ordinal)
            .ToArray();

        if (keys.Any(key => key.Customer.Length is 0 or > 50 || key.Customer.Any(ch => ch is < '0' or > '9')) ||
            keys.GroupBy(key => (key.Type, key.Customer)).Any(group => group.Count() > 1))
            throw new BusinessRuleException(409, "finance.registry_reconciliation");

        var parties = new List<DailyPartyAmount>();
        if (keys.Length == 0) return new DailyFinanceSnapshot(date, legal.Count + individuals.Count, parties);

        var names = keys.ToDictionary(key => (key.Type, key.Customer), key => key.Name);
        try
        {
            var connectionOptions = new SqlConnectionStringBuilder(connectionString) { ConnectTimeout = 5 };
            await using var connection = new SqlConnection(connectionOptions.ConnectionString);
            await connection.OpenAsync(Cancellation);

            foreach (var batch in keys.Chunk(500))
            {
                await using var command = connection.CreateCommand();
                command.CommandTimeout = 30;
                var values = new string[batch.Length];
                for (var i = 0; i < batch.Length; i++)
                {
                    var key = batch[i];
                    var parameter = $"@customer{i}";
                    values[i] = $"('{key.Type}', {parameter})";
                    command.Parameters.Add(parameter, SqlDbType.VarChar, 50).Value = key.Customer;
                }
                command.Parameters.Add("@date", SqlDbType.Date).Value = date;
                command.CommandText = BuildDailyFinanceSelect(string.Join(", ", values), maximumRows + 1 - parties.Count);
                await using var reader = await command.ExecuteReaderAsync(Cancellation);
                while (await reader.ReadAsync(Cancellation))
                {
                    if (reader.IsDBNull(2) || reader.GetInt64(5) > 0)
                        throw new BusinessRuleException(409, "finance.registry_reconciliation");
                    decimal? wcv = reader.IsDBNull(6) ? null : reader.GetDecimal(6);
                    if (wcv is { } collateral && decimal.Round(collateral, 2) != collateral)
                        throw new BusinessRuleException(409, "report.amount_out_of_range");
                    var type = reader.GetString(0);
                    var customer = reader.GetString(1);
                    parties.Add(new DailyPartyAmount(type, customer, names[(type, customer)], reader.GetString(2),
                        reader.GetDecimal(3), reader.GetDecimal(4), wcv));
                    if (parties.Count > maximumRows) throw new BusinessRuleException(503, "report.resource_limit");
                }
            }
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException or InvalidCastException or OverflowException)
        {
            _logger.LogWarning("Daily finance source unavailable. FailureType {FailureType}", error.GetType().Name);
            throw new BusinessRuleException(503, "finance.source_unavailable");
        }

        if (parties.Count == 0)
            throw new BusinessRuleException(503, "finance.incomplete_period");

        return new DailyFinanceSnapshot(date, keys.Length, parties);
    }

    private static string BuildDailyFinanceSelect(string values, int rowLimit) => $"""
        WITH Klijenti AS (
            SELECT Tip, Klijent FROM (VALUES {values}) AS v(Tip, Klijent)
        ),
        Konta AS (
            SELECT k.konto,
                MIN(CASE WHEN k.Finrep_BS IN ({SqlFinanceMonthlySource.BalanceCodes}) THEN 'BS'
                         WHEN k.Finrep_BS IN ({SqlFinanceMonthlySource.OffBalanceCodes}) THEN 'VB' END) AS Komponenta,
                COUNT(DISTINCT NULLIF(TRIM(k.Finrep_BS), ''))
                    + MAX(CASE WHEN NULLIF(TRIM(k.Finrep_BS), '') IS NULL THEN 1 ELSE 0 END) AS BrojMapiranja
            FROM glava.dbo.kontplan AS k
            GROUP BY k.konto
            HAVING COUNT(CASE WHEN k.Finrep_BS IN ({SqlFinanceMonthlySource.BalanceCodes}, {SqlFinanceMonthlySource.OffBalanceCodes}) THEN 1 END) > 0
        ),
        Knjizenja AS (
            SELECT c.Tip, c.Klijent, a.partija, a.konto, a.dindug, a.dinpot
            FROM Klijenti AS c
            JOIN glava.dbo.analitika AS a ON a.matbroj = c.Klijent
            WHERE c.Tip = 'PL' AND a.datum_val < DATEADD(day, 1, @date)
            UNION ALL
            SELECT c.Tip, c.Klijent, a.partija, a.konto, a.dindug, a.dinpot
            FROM Klijenti AS c
            JOIN glava.dbo.analitika AS a ON a.jmbg = c.Klijent
            WHERE c.Tip = 'FL' AND a.datum_val < DATEADD(day, 1, @date)
        ),
        PoPartiji AS (
            SELECT a.Tip, a.Klijent, NULLIF(TRIM(a.partija), '') AS Partija,
                SUM(CASE WHEN k.Komponenta = 'BS' THEN COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0) ELSE 0 END) AS Bilans,
                SUM(CASE WHEN k.Komponenta = 'VB' THEN COALESCE(a.dindug, 0) - COALESCE(a.dinpot, 0) ELSE 0 END) AS Vanbilans,
                COUNT_BIG(CASE WHEN k.BrojMapiranja > 1 THEN 1 END) AS NejasnaKnjizenja
            FROM Knjizenja AS a
            JOIN Konta AS k ON k.konto = a.konto
            GROUP BY a.Tip, a.Klijent, NULLIF(TRIM(a.partija), '')
        )
        SELECT TOP ({rowLimit}) p.Tip, p.Klijent, p.Partija, p.Bilans, p.Vanbilans, p.NejasnaKnjizenja, w.Wcv
        FROM PoPartiji AS p
        OUTER APPLY (
            SELECT TOP (1) SUM(COALESCE(a.WCV_Hfx, 0)) AS Wcv
            FROM glava.dbo.alokacijaKolaterala_M AS a
            WHERE a.matbroj = p.Klijent AND a.partija = p.Partija
              AND a.Datum_izvjestaja < DATEADD(day, 1, @date)
            GROUP BY CAST(a.Datum_izvjestaja AS date)
            ORDER BY CAST(a.Datum_izvjestaja AS date) DESC
        ) AS w
        ORDER BY p.Tip, p.Klijent, p.Partija;
        """;

    private static byte[] CreateDailyFinanceWorkbook(DailyFinanceSnapshot daily)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add("Dnevni izvještaj");
        sheet.Style.Font.FontName = "Amalia";
        sheet.Cell(1, 1).Value = $"Dnevna izloženost na dan {daily.Date:dd.MM.yyyy.}";
        sheet.Range(1, 1, 1, 8).Merge().Style.Font.Bold = true;
        sheet.Cell(2, 1).Value = $"Aktivnih verificiranih klijenata: {daily.RegistryClients}. "
            + $"Klijenata s obračunom: {daily.Parties.Select(row => (row.Type, row.Customer)).Distinct().Count()}. "
            + "Prazan WCV označava da presjek nije pronađen.";
        sheet.Range(2, 1, 2, 8).Merge();

        string[] headers = ["Vrsta lica", "Matbroj / JMBG", "Ime i prezime / Naziv", "Partija", "Bilans (BAM)", "VB ukupno (BAM)", "Ukupno (BAM)", "WCV (BAM)"];
        for (var index = 0; index < headers.Length; index++)
            sheet.Cell(3, index + 1).Value = headers[index];
        sheet.Range(3, 1, 3, headers.Length).Style.Font.Bold = true;
        for (var index = 0; index < daily.Parties.Count; index++)
        {
            var item = daily.Parties[index];
            var row = index + 4;
            sheet.Cell(row, 1).Value = item.Type;
            sheet.Cell(row, 2).Value = item.Customer;
            sheet.Cell(row, 3).Value = item.Name;
            sheet.Cell(row, 4).Value = item.Party;
            sheet.Cell(row, 5).Value = item.Balance;
            sheet.Cell(row, 6).Value = item.OffBalance;
            sheet.Cell(row, 7).Value = item.Balance + item.OffBalance;
            if (item.Wcv is { } wcv) sheet.Cell(row, 8).Value = wcv;
        }
        if (daily.Parties.Count > 0)
        {
            sheet.Range(4, 5, daily.Parties.Count + 3, 8).Style.NumberFormat.Format = "#,##0.00";
            sheet.Range(3, 1, daily.Parties.Count + 3, 8).SetAutoFilter();
        }
        sheet.Columns(1, 8).AdjustToContents();
        sheet.SheetView.FreezeRows(3);
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private sealed record LegacyExposure(string? Currency, bool? IsLimitBreached, decimal? RegulatoryCapital, decimal? CoreCapital, bool IsActive = true);

    private static ExposureSnapshotRow? ApplyLegacyExposure(ExposureSnapshotRow row, string? metadata)
    {
        if (string.IsNullOrWhiteSpace(metadata)) return row;
        try
        {
            var legacy = JsonSerializer.Deserialize<LegacyExposure>(metadata);
            if (legacy is null) return row;
            if (!legacy.IsActive) return null;
            row.Currency = legacy.Currency ?? row.Currency;
            row.IsLimitBreached = legacy.IsLimitBreached ?? row.IsLimitBreached;
            row.RegulatoryCapital = legacy.RegulatoryCapital ?? row.RegulatoryCapital;
            row.CoreCapital = legacy.CoreCapital ?? row.CoreCapital;
            return row;
        }
        catch (JsonException) { return row; }
    }

    private static decimal SnapshotTotal(IReadOnlyList<ExposureSnapshotRow> rows)
    {
        const decimal maximum = 9_999_999_999_999_999.99m;
        try
        {
            if (rows.Any(row => new[] { row.CurrentExposure, row.ExposureLimit, row.RegulatoryCapital, row.CoreCapital, row.BalanceExposure ?? 0, row.OffBalanceExposure ?? 0 }
                    .Any(value => Math.Abs(value) > maximum || decimal.Round(value, 2) != value)))
                throw new OverflowException();
            var total = rows.Sum(row => row.CurrentExposure);
            if (Math.Abs(total) > maximum) throw new OverflowException();
            return total;
        }
        catch (OverflowException)
        {
            throw new BusinessRuleException(409, "report.amount_out_of_range");
        }
    }

    private async Task<List<LimitExportRow>> GetLimitExportRowsAsync(long? legalEntityId)
    {
        var baseQuery =
            from limit in _context.Limiti.AsNoTracking()
            join entity in _context.LegalEntities.AsNoTracking() on limit.LegalEntityId equals entity.Id
            select new { limit, entity, capital = limit.Capital };

        if (legalEntityId.HasValue)
            baseQuery = baseQuery.Where(x => x.limit.LegalEntityId == legalEntityId.Value);

        return await baseQuery
            .OrderBy(x => x.entity.Name)
            .Select(x => new LimitExportRow
            {
                Naziv = x.entity.Name,
                IsResident = x.entity.IsResident,
                FbaId = x.entity.FbaId,
                TaxNumber = x.entity.TaxNumber,
                MaticniBroj = x.entity.MaticniBroj,
                Matbroj = x.entity.Matbroj,
                TipLimita = x.limit.TipLimita,
                OdobreniLimit = x.limit.OdobreniLimit,
                MaksimalnaOcekivanaUtilizacija = x.limit.MaksimalnaOcekivanaUtilizacija,
                RokOcekivaneUtilizacije = x.limit.RokOcekivaneUtilizacije,
                Komentar = x.limit.Komentar,
                RegulatorniKapital = x.capital != null ? x.capital.RegulatoryCapital : (decimal?)null,
                OsnovniKapital = x.capital != null ? x.capital.CoreCapital : (decimal?)null,
            })
            .ToListAsync(Cancellation);
    }

    private static byte[] BuildLimitsExcel(List<LimitExportRow> rows) =>
        RegistryExcelExporter.Create(
            "Limiti",
            ["Naziv", "Rezidentnost", "FBA ID", "Porezni broj", "Matični broj", "Matbroj", "Tip limita", "Odobreni limit", "Maksimalna očekivana utilizacija", "Rok očekivane utilizacije", "Komentar", "Regulatorni kapital", "Osnovni kapital"],
            rows.Select(r => (IReadOnlyList<object?>)
            [r.Naziv, r.IsResident ? "Rezident" : "Nerezident", r.FbaId, r.TaxNumber, r.MaticniBroj, r.Matbroj, r.TipLimita, r.OdobreniLimit, r.MaksimalnaOcekivanaUtilizacija, r.RokOcekivaneUtilizacije, r.Komentar, r.RegulatorniKapital, r.OsnovniKapital]));

    private static byte[] GenerateExposureExcel(List<ExposureSnapshotRow> rows, bool isFinrep, string sheetTitle)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Izvještaj");

        ws.Cell(1, 1).Value = sheetTitle;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontName = "Amalia";
        ws.Cell(1, 1).Style.Font.FontSize = 20;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromArgb(0x18, 0x18, 0x18);
        ws.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromArgb(0xFF, 0xE6, 0x00);
        ws.Row(1).Height = 34;
        var columnCount = isFinrep ? 10 : 7;
        ws.Range(1, 1, 1, columnCount).Merge();

        ws.Cell(2, 1).Value = BackendMessages.Message("workbook.generated.at", DateTime.Now);
        ws.Cell(2, 1).Style.Font.Italic = true;
        ws.Cell(2, 1).Style.Font.FontName = "Amalia";
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromArgb(0x55, 0x55, 0x55);
        ws.Range(2, 1, 2, columnCount).Merge();

        string[] headers =
        [
            "Naziv", "Limit izloženosti", "Trenutna izloženost", "Valuta",
            "Regulatorni kapital", "Osnovni kapital", "Kreirao"
        ];

        if (isFinrep)
        {
            headers[2] = "Regulatorno izvještavanje";
            headers = [.. headers, "Matbroj", "Bilans_exponiranost_bez_Ulaganja_sredstava_poreza", "VB_Ukupno"];
        }

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(3, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontName = "Amalia";
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(0x1A, 0x1A, 0x1A);
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }
        ws.Row(3).Height = 26;

        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var row = 4 + i;
            var bg = i % 2 == 0 ? XLColor.White : XLColor.FromArgb(0xF5, 0xF5, 0xF5);
            var breachedBg = XLColor.FromArgb(0xFF, 0xEB, 0xEB);
            var rowBg = r.IsLimitBreached ? breachedBg : bg;

            ws.Cell(row, 1).Value = r.Naziv;
            SetNum(ws.Cell(row, 2), r.ExposureLimit, rowBg);
            SetNum(ws.Cell(row, 3), r.CurrentExposure, rowBg);
            ws.Cell(row, 4).Value = r.Currency;
            SetNum(ws.Cell(row, 5), r.RegulatoryCapital, rowBg);
            SetNum(ws.Cell(row, 6), r.CoreCapital, rowBg);
            ws.Cell(row, 7).Value = r.CreatedBy;

            if (isFinrep)
            {
                ws.Cell(row, 8).Value = r.Matbroj;
                if (r.BalanceExposure is { } balance) SetNum(ws.Cell(row, 9), balance, rowBg);
                if (r.OffBalanceExposure is { } offBalance) SetNum(ws.Cell(row, 10), offBalance, rowBg);
            }

            for (int c = 1; c <= columnCount; c++)
            {
                ws.Cell(row, c).Style.Font.FontName = "Amalia";
                if (c is not (2 or 3 or 5 or 6))
                    ws.Cell(row, c).Style.Fill.BackgroundColor = rowBg;
            }
        }

        var tableRange = ws.Range(3, 1, Math.Max(3, 3 + rows.Count), columnCount);
        tableRange.Style.Border.InsideBorder = XLBorderStyleValues.Hair;
        tableRange.Style.Border.InsideBorderColor = XLColor.FromArgb(0xDD, 0xDD, 0xDD);
        tableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tableRange.SetAutoFilter();
        ws.Columns().AdjustToContents();
        ws.Columns(1, columnCount).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Column(1).Width = Math.Max(ws.Column(1).Width, 28);
        ws.SheetView.FreezeRows(3);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void SetNum(IXLCell cell, decimal value, XLColor bg)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = "#,##0.00";
        cell.Style.Fill.BackgroundColor = bg;
    }

    // DataSnapshot can hold a large historical JSON payload. Project only
    // summary columns in SQL; loading the entity here would transfer all
    // snapshot bytes for every item on the report list.
    private static readonly System.Linq.Expressions.Expression<Func<Report, ReportDTO>> ReportDtoProjection = r => new ReportDTO
    {
        Id = r.Id,
        DataSource = r.DataSource ?? "legacy.unspecified",
        ReportType = r.ReportType,
        ReportDate = r.ReportDate,
        TotalClients = r.TotalClients,
        ClientsWithBreachedLimit = r.ClientsWithBreachedLimit,
        TotalExposure = r.TotalExposure,
        CreatedBy = r.CreatedBy,
        CreatedAt = r.CreatedAt
    };

    private static readonly Func<Report, ReportDTO> ReportDtoMapper = ReportDtoProjection.Compile();
    private static ReportDTO MapReportToDto(Report report) => ReportDtoMapper(report);

    /// <summary>Snapshot reda izloženosti/kapitala klijenta — koristi se za DataSnapshot izvještaja (Kapital modul).</summary>
    private sealed class ExposureSnapshotRow
    {
        // Registry metadata captured at generation, not a new finance classification rule.
        public string? GccNumber { get; set; }
        public string? GccName { get; set; }
        public bool? IsLargeExposure { get; set; }
        public string? Matbroj { get; set; }
        public string Naziv { get; set; } = string.Empty;
        public decimal ExposureLimit { get; set; }
        public decimal CurrentExposure { get; set; }
        public decimal? BalanceExposure { get; set; }
        public decimal? OffBalanceExposure { get; set; }
        public string Currency { get; set; } = "BAM";
        public bool IsLimitBreached { get; set; }
        public decimal RegulatoryCapital { get; set; }
        public decimal CoreCapital { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
    }

    /// <summary>Red za Excel export limita (po vrsti limita, jedan klijent ili svi klijenti).</summary>
    private sealed class LimitExportRow
    {
        public string Naziv { get; set; } = string.Empty;
        public bool IsResident { get; set; }
        public string? FbaId { get; set; }
        public string? TaxNumber { get; set; }
        public string? MaticniBroj { get; set; }
        public string? Matbroj { get; set; }
        public string TipLimita { get; set; } = string.Empty;
        public decimal? OdobreniLimit { get; set; }
        public decimal? MaksimalnaOcekivanaUtilizacija { get; set; }
        public DateTime? RokOcekivaneUtilizacije { get; set; }
        public string? Komentar { get; set; }
        public decimal? RegulatorniKapital { get; set; }
        public decimal? OsnovniKapital { get; set; }
    }
}
