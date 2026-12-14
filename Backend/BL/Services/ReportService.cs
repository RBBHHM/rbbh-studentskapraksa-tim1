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

public partial class ReportService : IReportService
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
        if (string.Equals(_configuration?["FinanceDaily:Enabled"], "true", StringComparison.OrdinalIgnoreCase))
            return await GenerateRegulatoryDailyAsync(createdBy);

        var snapshot = await BuildExposureSnapshotAsync();
        var report = new Report
        {
            ReportType = "DAILY",
            ReportDate = DateTime.UtcNow.Date,
            TotalClients = snapshot.Count,
            ClientsWithBreachedLimit = snapshot.Count(row => row.IsLimitBreached),
            TotalExposure = SnapshotTotal(snapshot),
            DataSnapshot = JsonSerializer.Serialize(snapshot),
            DataSource = "local.clientlimits",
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

    public async Task<ReportDTO> GenerateMonthlyReportAsync(int year, int month, string createdBy)
    {
        if (year < 2000 || year > DateTime.UtcNow.Year) throw new ValidationException("year", BackendMessages.Message("errors.report.year.invalid"));
        if (month is < 1 or > 12) throw new ValidationException("month", BackendMessages.Message("errors.report.month.range"));
        if (string.Equals(_configuration?["FinanceMonthly:InternalByParty"], "true", StringComparison.OrdinalIgnoreCase))
            return await GenerateInternalMonthlyAsync(year, month, createdBy);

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

    public async Task<ReportDTO> GenerateRegulatoryDailyAsync(string createdBy)
    {
        if (!await CanReadDailyFinanceAsync())
            throw new BusinessRuleException(403, "forbidden");
        if (_configuration?.GetValue<bool>("FinanceDaily:Enabled") != true)
            throw new BusinessRuleException(503, "finance.source_not_configured");

        var date = await ReadDailyReportingDateAsync();
        return await GenerateInternalFinanceReportAsync(date, createdBy, daily: true);
    }

    public Task<ReportDTO> GenerateRegulatoryMonthlyAsync(int year, int month, string createdBy)
    {
        if (_configuration?.GetValue<bool>("FinanceMonthly:InternalByParty") != true || _finance?.IsConfigured != true)
            throw new BusinessRuleException(503, "finance.source_not_configured");

        return GenerateInternalMonthlyAsync(year, month, createdBy);
    }

    public Task<ReportListDTO> GetRegulatoryReportsAsync(bool monthly, int page, int pageSize) =>
        ListReportsAsync(monthly ? "MONTHLY" : "DAILY", page, pageSize, regulatory: true);

    public Task<ReportListDTO> GetDailyReportsAsync(int page, int pageSize) =>
        ListReportsAsync("DAILY", page, pageSize);

    public Task<ReportListDTO> GetMonthlyReportsAsync(int page, int pageSize) =>
        ListReportsAsync("MONTHLY", page, pageSize);

    // Both report lists use identical filtering, stable ordering and bounded
    // pagination; centralizing their read path avoids diverging contracts.
    private async Task<ReportListDTO> ListReportsAsync(string reportType, int page, int pageSize, bool regulatory = false)
    {
        page = Math.Clamp(page, 1, 1_000_000);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var query = _context.Reports.AsNoTracking().Where(r => r.ReportType == reportType);
        if (regulatory)
            query = query.Where(r => r.DataSource == InternalDailySource || r.DataSource == AnalstanjaSource || r.DataSource == LegacyInternalDailySource ||
                r.DataSource == "finance.daily.analitika" || r.DataSource == InternalMonthlySource ||
                r.DataSource == "finance.monthlyhistory" || r.DataSource == FbaMonthlySource);

        var ordered = query.OrderByDescending(r => r.ReportDate).ThenByDescending(r => r.CreatedAt).ThenBy(r => r.Id);

        var items = await ordered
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

        return await BuildLimitsExcel(rows);
    }

    public async Task<byte[]> ExportAllClientsWithLimitsAsync()
    {
        var rows = await GetLimitExportRowsAsync(legalEntityId: null);
        return await BuildLimitsExcel(rows);
    }

    public async Task<byte[]> ExportGeneratedReportAsync(long reportId)
    {
        var report = await _context.Reports.AsNoTracking().FirstOrDefaultAsync(item => item.Id == reportId && item.IsActive)
            ?? throw new ValidationException("reportId", BackendMessages.Message("validation.report.missing"));
        if (report.DataSource == FbaMonthlySource)
        {
            if (!await CanReadDailyFinanceAsync())
                throw new BusinessRuleException(403, "forbidden");
            var fba = JsonSerializer.Deserialize<FbaMonthlySnapshot>(report.DataSnapshot ?? "")
                ?? throw new BusinessRuleException(503, "finance.incomplete_period");
            return CreateFbaWorkbook(fba);
        }
        if (report.DataSource is InternalMonthlySource or InternalDailySource or AnalstanjaSource or LegacyInternalDailySource)
        {
            if (!await CanReadDailyFinanceAsync())
                throw new BusinessRuleException(403, "forbidden");
            var monthly = JsonSerializer.Deserialize<MonthlyPartySnapshot>(report.DataSnapshot ?? "")
                ?? throw new BusinessRuleException(503, "finance.incomplete_period");
            return CreateInternalFinanceWorkbook(monthly, report.DataSource is InternalDailySource or AnalstanjaSource or LegacyInternalDailySource);
        }
        if (report.DataSource == DailyFinanceSource)
        {
            if (!await CanReadDailyFinanceAsync())
                throw new BusinessRuleException(403, "forbidden");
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
    private sealed record DailyPartyAmount(string Type, string Customer, string Name, string Party, decimal Balance, decimal OffBalance);
    private sealed record DailyFinanceKey(string Type, string Customer, string Name);

    private async Task<bool> CanReadDailyFinanceAsync()
    {
        var user = _actor?.HttpContext?.User;
        return user is not null && _authorization is not null
            && (await _authorization.AuthorizeAsync(user, ApplicationPolicies.LegalPersonsRead)).Succeeded
            && (await _authorization.AuthorizeAsync(user, ApplicationPolicies.PhysicalPersonsRead)).Succeeded;
    }

    private async Task<DateTime> ReadDailyReportingDateAsync()
    {
        var settings = _configuration?.GetSection("FinanceMonthly").Get<FinanceMonthlyOptions>();
        if (settings is null || string.IsNullOrWhiteSpace(settings.ConnectionString) || settings.Currency != "BAM")
            throw new BusinessRuleException(503, "finance.source_not_configured");

        try
        {
            var options = settings.ConnectionOptions(_configuration?["FinanceDaily:Database"]);
            await using var connection = new SqlConnection(options.ConnectionString);
            await connection.OpenAsync(Cancellation);
            await using var command = connection.CreateCommand();
            command.CommandTimeout = 10;
            command.CommandText = """
                SELECT TOP (1) 1
                FROM glava.dbo.RBBH_Kalendar
                WHERE Izvjestavanje = 1 AND Datum >= @today AND Datum < DATEADD(day, 1, @today);
                """;
            var today = DateTime.UtcNow.Date;
            command.Parameters.Add("@today", SqlDbType.Date).Value = today;
            // Eligibility belongs to the processing day. The report describes the previous day.
            if (await command.ExecuteScalarAsync(Cancellation) is int) return today.AddDays(-1);
            throw new BusinessRuleException(409, "finance.calendar_closed");
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException)
        {
            _logger.LogWarning("Daily reporting calendar unavailable. FailureType {FailureType}, SqlNumber {SqlNumber}",
                error.GetType().Name, (error as SqlException)?.Number);
            throw new BusinessRuleException(503, "finance.source_unavailable");
        }
    }

    private const int MaximumFinanceRows = 20_000;

    private async Task<DailyFinanceKey[]> GetFinanceRegistryAsync(DateTime date)
    {
        var legal = await _context.LegalEntities.AsNoTracking()
            .Where(person => person.IsActive && person.Status.ToUpper() == "VERIFIED")
            .Where(person => (!person.DateFrom.HasValue || person.DateFrom.Value < date.AddDays(1)) && (!person.DateTo.HasValue || person.DateTo.Value >= date))
            .Select(person => new { Key = person.Matbroj ?? person.MaticniBroj, person.Name }).Take(MaximumFinanceRows + 1).ToListAsync(Cancellation);
        var individuals = await _context.Set<RelatedPerson>().AsNoTracking()
            .Where(person => person.IsActive && person.Status == RelatedPersonStatus.Verified)
            .Where(person => (!person.DateFrom.HasValue || person.DateFrom.Value < date.AddDays(1)) && (!person.DateTo.HasValue || person.DateTo.Value >= date))
            .Select(person => new { Key = person.JMBG, Name = person.FirstName + " " + person.LastName }).Take(MaximumFinanceRows + 1).ToListAsync(Cancellation);
        if (legal.Count + individuals.Count > MaximumFinanceRows)
            throw new BusinessRuleException(503, "report.resource_limit");

        var keys = legal.Select(person => new DailyFinanceKey("PL", person.Key?.Trim() ?? "", person.Name))
            .Concat(individuals.Select(person => new DailyFinanceKey("FL", person.Key?.Trim() ?? "", person.Name.Trim())))
            .Distinct()
            .OrderBy(key => key.Type, StringComparer.Ordinal).ThenBy(key => key.Customer, StringComparer.Ordinal)
            .ToArray();

        if (keys.Any(key => key.Customer.Length is 0 or > 50 || key.Customer.Any(ch => ch is < '0' or > '9')) ||
            keys.GroupBy(key => (key.Type, key.Customer)).Any(group => group.Count() > 1))
            throw new BusinessRuleException(409, "finance.invalid_keys");
        return keys;
    }

    private static string ReportWorksheetName(string key, string fallback)
    {
        var name = BackendMessages.Message(key).Trim();
        return name.Length is > 0 and <= 31 && name.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) < 0 &&
            !name.StartsWith('\'') && !name.EndsWith('\'') ? name : fallback;
    }

    private static byte[] CreateDailyFinanceWorkbook(DailyFinanceSnapshot daily)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(ReportWorksheetName("workbook.reports.daily.sheet", "Dnevni izvještaj"));
        sheet.Style.Font.FontName = "Amalia";
        sheet.Cell(1, 1).Value = BackendMessages.Message("workbook.reports.daily.title", daily.Date);
        sheet.Range(1, 1, 1, 7).Merge().Style.Font.Bold = true;
        sheet.Cell(2, 1).Value = BackendMessages.Message("workbook.reports.daily.summary",
            daily.RegistryClients, daily.Parties.Select(row => (row.Type, row.Customer)).Distinct().Count());
        sheet.Range(2, 1, 2, 7).Merge();

        string[] headers = [
            BackendMessages.Message("workbook.reports.person-type"), BackendMessages.Message("workbook.reports.identifier"),
            BackendMessages.Message("workbook.reports.name"), BackendMessages.Message("workbook.reports.account"),
            BackendMessages.Message("workbook.reports.balance"), BackendMessages.Message("workbook.reports.off-balance"),
            BackendMessages.Message("workbook.reports.total")
        ];
        for (var index = 0; index < headers.Length; index++)
            sheet.Cell(3, index + 1).Value = headers[index];
        sheet.Range(3, 1, 3, headers.Length).Style.Font.Bold = true;
        for (var index = 0; index < daily.Parties.Count; index++)
        {
            var item = daily.Parties[index];
            var row = index + 4;
            sheet.Cell(row, 1).Value = BackendMessages.Message(item.Type == "FL" ? "workbook.reports.physical" : "workbook.reports.legal");
            sheet.Cell(row, 2).Value = item.Customer;
            sheet.Cell(row, 3).Value = item.Name;
            sheet.Cell(row, 4).Value = item.Party;
            sheet.Cell(row, 5).Value = item.Balance;
            sheet.Cell(row, 6).Value = item.OffBalance;
            sheet.Cell(row, 7).Value = item.Balance + item.OffBalance;
        }
        if (daily.Parties.Count > 0)
        {
            sheet.Range(4, 5, daily.Parties.Count + 3, 7).Style.NumberFormat.Format = "#,##0.00";
            sheet.Range(3, 1, daily.Parties.Count + 3, 7).SetAutoFilter();
        }
        sheet.Columns(1, 7).AdjustToContents();
        sheet.SheetView.FreezeRows(3);
        WorkbookDropdowns.Apply(workbook, sheet, headers, 3, ReportPersonTypeDropdown(headers[0]));
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }


    private const string InternalMonthlySource = "finance.monthly.parties";
    private const string LegacyInternalDailySource = "finance.daily.analitika.metrics";
    private const string AnalstanjaSource = "finance.daily.analstanja";
    private const string InternalDailySource = "finance.daily.finrep";
    private sealed record MonthlyPartySnapshot(DateTime Date, int RegistryClients, List<MonthlyParty> Parties, string? SourceTable = null);
    private sealed record MonthlyParty(string Type, string Customer, string Name, string? Party, decimal[] Amounts);

    // Financial mapping V2 ISPRAVNO, Sheet3. Keep the workbook's component order.
    private static readonly MonthlyMetric[] InternalMonthlyMetrics =
    [
        new("Krediti", "'1020100', '1020101', '1020102', '1020108'"),
        new("AVR_PVR_Krediti", "'1020105', '1020104'"),
        new("Efekti_Modifikacija", "'1020106'"),
        new("IV_FV", "'1020110', '1020204'"),
        new("Gotovina_gotovinski_ekvivalenti_OR", "'1010100', '1010200', '1010202', '1010204', '1010300', '1010400'"),
        new("Vrijednosni_papiri", "'1030100', '1030101'"),
        new("Kamate_Naknade", "'1010206', '1010302', '1020200', '1020201', '1020300', '1030200', '1020202'"),
        new("Ulaganja_FV", "'1040100', '1040101', '1040200', '1040201'"),
        new("Ostala_finansijska_imovina", "'1020400'"),
        new("Ukupna_Fin_imovina", ""),
        new("Unaprijed_placeni_porez_na_dobit", "'1080100'"),
        new("Odgodjena_poreska_imovina", "'1080101'"),
        new("Stalna_Sredstva", "'1090100', '1090101', '1090102', '1090200', '1090201', '1090300', '1090301', '1090302', '1100200', '1100201', '1110100'"),
        new("Ulaganja_u_zavisna_drustva", "'1070300', '1070200', '1070301'"),
        new("Ostala_nefinansijska_imovina", "'1120100', '1120102'"),
        new("Ukupna_Nefin_imovina", ""),
        new("Bilans_exponiranost", ""),
        new("Bilans_exponiranost_bez_Ulaganja", ""),
        new("Bilans_IV", "'1010201', '1010203', '1010301', '1010304', '1020103', '1020109', '1020203', '1020301', '1020401', '1030102', '1030203'"),
        new("Bilans_Neto", ""),
        new("VB_Potencijalne_obaveze", "'4010100', '4010101', '4010102', '4010104', '4010109'", true),
        new("VB_Neiskoristeni_limiti", "'4010103', '4010105', '4010106'", true),
        new("VB_Ukupno", ""),
        new("VB_IV", "'2080100'", true),
        new("VB_Neto", ""),
        new("Ukupno_Bilans_VB", ""),
        new("Ukupno_IV", ""),
        new("Bilans_VB_Neto", "")
    ];

    private async Task<ReportDTO> GenerateInternalMonthlyAsync(int year, int month, string createdBy)
    {
        if (!await CanReadDailyFinanceAsync())
            throw new BusinessRuleException(403, "forbidden");

        var date = new DateTime(year, month, DateTime.DaysInMonth(year, month));
        if (date >= DateTime.UtcNow.Date)
            throw new BusinessRuleException(400, "report.invalid_period");

        return await GenerateInternalFinanceReportAsync(date, createdBy, daily: false);
    }

    private async Task<ReportDTO> GenerateInternalFinanceReportAsync(DateTime date, string createdBy, bool daily)
    {
        var monthly = await ReadInternalFinanceAsync(date, daily);
        var clientTotals = monthly.Parties.GroupBy(row => (row.Type, row.Customer))
            .ToDictionary(group => group.Key, group => group.Sum(row => row.Amounts[25]));
        var limits = await ReadReportLimitsAsync();
        var total = SnapshotTotal(monthly.Parties.Select(row => new ExposureSnapshotRow
        {
            CurrentExposure = row.Amounts[25]
        }).ToArray());

        var report = new Report
        {
            ReportType = daily ? "DAILY" : "MONTHLY",
            ReportDate = date,
            TotalClients = clientTotals.Count,
            ClientsWithBreachedLimit = CountBankLimitBreaches(limits, clientTotals),
            TotalExposure = total,
            DataSnapshot = JsonSerializer.Serialize(monthly),
            DataSource = daily ? (monthly.SourceTable is null ? AnalstanjaSource : InternalDailySource) : InternalMonthlySource,
            CreatedBy = createdBy,
            CreatedAt = DateTime.UtcNow,
            IsActive = true
        };
        _context.Reports.Add(report);
        _context.AuditLogs.Add(Helpers.BusinessAudit.Create("Report", "GENERATE", createdBy, _actor,
            newValues: new { report.ReportType, report.ReportDate, report.DataSource, report.TotalClients, report.TotalExposure }));
        await _context.SaveChangesAsync(Cancellation);
        var result = MapReportToDto(report);
        result.RegistryClients = monthly.RegistryClients;
        return result;
    }

    private async Task<MonthlyPartySnapshot> ReadInternalFinanceAsync(DateTime date, bool daily)
    {
        var settings = _configuration?.GetSection("FinanceMonthly").Get<FinanceMonthlyOptions>();
        if (settings is null || string.IsNullOrWhiteSpace(settings.ConnectionString) || settings.Currency != "BAM")
            throw new BusinessRuleException(503, "finance.source_not_configured");

        string? table = null;
        var keys = await GetFinanceRegistryAsync(date);
        if (keys.Length == 0)
            throw new BusinessRuleException(409, "report.no_eligible_clients");

        // The FinRep archive uses one identifier column for both types.
        if ((!daily || settings.UseDailyCore) && keys.GroupBy(key => key.Customer).Any(group => group.Count() > 1))
            throw new BusinessRuleException(409, "finance.invalid_keys");

        var started = System.Diagnostics.Stopwatch.StartNew();
        var parties = new List<MonthlyParty>();
        var names = keys.ToDictionary(key => (key.Type, key.Customer), key => key.Name);

        var phase = "OpenConnection";
        try
        {
            var options = settings.ConnectionOptions(daily ? _configuration?["FinanceDaily:Database"] : null);
            await using var connection = new SqlConnection(options.ConnectionString);
            await connection.OpenAsync(Cancellation);
            phase = "ReadRegisterFilters";
            var metrics = await ReadMetricsAsync(connection, settings, _logger, Cancellation);
            var directMetrics = metrics.Select((metric, index) => (Metric: metric, Index: index))
                .Where(item => item.Metric.Codes.Length > 0).ToArray();
            var overlap = OverlapCondition(metrics, "a.Finrep_BS");
            phase = "ResolveBalancePeriod";
            var core = await settings.ResolveCoreAsync(connection, daily, DateOnly.FromDateTime(date), Cancellation);
            table = core?.Table ?? (daily ? null : SqlFinanceMonthlySource.Identifier(settings.ResolveMonthlyTable(DateOnly.FromDateTime(date))));
            var analytical = table is null;
            if (core is null && table is not null)
                await SqlFinanceMonthlySource.EnsureMonthlyTableAsync(connection, table, Cancellation);
            phase = "ReadDailySnapshot";
            var dailySnapshot = analytical ? await ReadDailySnapshotAsync(connection, date) : (DateTime?)null;
            // Send identifiers once. A join per 500 clients would rescan the same balance repeatedly.
            {
                await using var command = connection.CreateCommand();
                command.CommandTimeout = 30;
                command.Parameters.Add("@customers", SqlDbType.NVarChar, -1).Value =
                    JsonSerializer.Serialize(keys.Select(k => new { k.Type, k.Customer }));
                core?.Bind(command);
                if (dailySnapshot is { } snapshot)
                    command.Parameters.Add("@snapshot", SqlDbType.DateTime).Value = snapshot;
                var selection = string.Join(", ", directMetrics.Select(item =>
                    $"SUM(CASE WHEN a.Finrep_BS IN ({item.Metric.Codes})"
                    + (!analytical && item.Metric.Exclude720 ? " AND a.FBA_BS <> '720'" : "")
                    + $" THEN a.Amount ELSE 0 END) AS M{item.Index}"));
                var allCodes = string.Join(", ", directMetrics.Select(item => item.Metric.Codes));
                var vbCodes = string.Join(", ", directMetrics.Where(item => item.Metric.Exclude720).Select(item => item.Metric.Codes));
                var outputColumns = string.Join(", ", directMetrics.Select(item => $"p.M{item.Index}"));
                var rowLimit = MaximumFinanceRows + 1;

                var source = analytical ? BuildDailyMetricSource(allCodes) : $"""
                    Stavke AS (
                        SELECT a.Tip, a.Klijent, NULLIF(TRIM(CONVERT(varchar(128), a.Partija)), '') AS Partija,
                            a.Finrep_BS, NULLIF(TRIM(CONVERT(varchar(32), a.FBA_BS)), '') AS FBA_BS,
                            TRY_CONVERT(decimal(38,12), a.saldo) AS Amount
                        FROM #MatchedBalances AS a
                    )
                    """;
                var invalid = analytical ? "a.InvalidMapping = 1"
                    : $"a.Finrep_BS IN ({vbCodes}) AND a.FBA_BS IS NULL";
                var included = analytical ? "" : $"WHERE a.Finrep_BS NOT IN ({vbCodes}) OR a.FBA_BS <> '720' OR a.FBA_BS IS NULL";

                var prepare = analytical ? """
                    WITH Klijenti AS (
                        SELECT Tip, Klijent FROM OPENJSON(@customers)
                        WITH (Tip varchar(2) '$.Type', Klijent varchar(50) '$.Customer')
                    ),
                    """ : SqlFinanceMonthlySource.MatchBalancesSql(table!, "[Maticni_broj]", true,
                        "a.Partija, a.Finrep_BS, a.FBA_BS, a.saldo",
                        $"{core?.DatePredicate} AND a.Finrep_BS IN ({allCodes})") + "\nWITH";
                command.CommandText = $"""
                    {prepare}
                    {source},
                    PoPartiji AS (
                        SELECT a.Tip, a.Klijent, a.Partija, {selection},
                            COUNT_BIG(CASE WHEN ({invalid}) THEN 1 END) AS InvalidRows,
                            COUNT_BIG(CASE WHEN a.Amount IS NULL THEN 1 END) AS MissingAmounts,
                            COUNT_BIG(CASE WHEN ({overlap}) AND a.Amount <> 0 THEN 1 END) AS AmbiguousRows
                        FROM Stavke AS a
                        {included}
                        GROUP BY a.Tip, a.Klijent, a.Partija
                    )
                    SELECT TOP ({rowLimit}) p.Tip, p.Klijent, p.Partija, p.InvalidRows, p.AmbiguousRows, p.MissingAmounts, {outputColumns}
                    FROM PoPartiji AS p
                    ORDER BY p.Tip, p.Klijent, p.Partija OPTION (RECOMPILE);
                    """;

                phase = "ExecuteFinanceQuery";
                await using var reader = await command.ExecuteReaderAsync(Cancellation);
                phase = "ReadFinanceRows";
                while (await reader.ReadAsync(Cancellation))
                {
                    if (reader.GetInt64(4) > 0)
                        throw AmbiguousInvestment(_logger, date);
                    // SQL groups missing accounts by type and client. Store null so the
                    // display label never becomes an account number or an aggregation key.
                    var party = reader.IsDBNull(2) ? null : reader.GetString(2);
                    if (reader.GetInt64(3) > 0)
                        throw new BusinessRuleException(409, analytical ? "finance.account_mapping" : "finance.missing_classification");
                    if (reader.GetInt64(5) > 0)
                        throw new BusinessRuleException(409, "finance.missing_amount");

                    var amounts = new decimal[InternalMonthlyMetrics.Length];
                    for (var i = 0; i < directMetrics.Length; i++)
                        amounts[directMetrics[i].Index] = reader.GetDecimal(6 + i);
                    CalculateMonthlyTotals(amounts);

                    if (amounts.Any(value => decimal.Round(value, 2) != value))
                        throw new BusinessRuleException(409, "report.amount_out_of_range");
                    var type = reader.GetString(0);
                    var client = reader.GetString(1);
                    parties.Add(new MonthlyParty(type, client, names[(type, client)], party, amounts));
                    if (parties.Count > MaximumFinanceRows) throw new BusinessRuleException(503, "report.resource_limit");
                }
            }
        }
        catch (OperationCanceledException) when (Cancellation.IsCancellationRequested)
        {
            if (_actor?.HttpContext is { } http) http.Items["FinancePhase"] = phase;
            throw;
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException or InvalidCastException or OverflowException)
        {
            var sql = error as SqlException;
            _logger.LogWarning("Internal finance source unavailable. Daily {Daily}, ReportDate {ReportDate}, Phase {Phase}, FailureType {FailureType}, SqlNumber {SqlNumber}, Clients {Clients}, RowsRead {RowsRead}, ElapsedMs {ElapsedMs}, SqlConnectionId {SqlConnectionId}, TraceId {TraceId}",
                daily, date, phase, error.GetType().Name, sql?.Number, keys.Length, parties.Count, started.ElapsedMilliseconds,
                sql?.ClientConnectionId, System.Diagnostics.Activity.Current?.TraceId.ToString());
            throw new BusinessRuleException(503, sql?.Number == -2 && phase is ("ExecuteFinanceQuery" or "ReadFinanceRows")
                ? "finance.query_timeout" : "finance.source_unavailable");
        }

        if (parties.Count == 0)
        {
            _logger.LogWarning("Report has no matching mapped financial rows. Daily {Daily}, ReportDate {ReportDate}, RegistryClients {RegistryClients}",
                daily, date, keys.Length);
            throw new BusinessRuleException(503, "finance.no_balances");
        }
        return new MonthlyPartySnapshot(date, keys.Length, parties, table);
    }

    private async Task<DateTime> ReadDailySnapshotAsync(SqlConnection connection, DateTime reportDate)
    {
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 15;
        command.CommandText = """
            SELECT TOP (2) datumP
            FROM glava.dbo.analstanja
            WHERE datumP >= @snapshotDay AND datumP < DATEADD(day, 1, @snapshotDay)
            GROUP BY datumP
            ORDER BY datumP;
            """;
        var snapshotDay = reportDate.AddDays(1);
        command.Parameters.Add("@snapshotDay", SqlDbType.Date).Value = snapshotDay;
        await using var reader = await command.ExecuteReaderAsync(Cancellation);
        if (!await reader.ReadAsync(Cancellation))
        {
            _logger.LogWarning("Daily analstanja snapshot missing. ReportDate {ReportDate}, ExpectedSnapshotDay {ExpectedSnapshotDay}",
                reportDate, snapshotDay);
            throw new BusinessRuleException(503, "finance.incomplete_period");
        }

        var snapshot = reader.GetDateTime(0);
        if (await reader.ReadAsync(Cancellation))
        {
            _logger.LogWarning("Daily analstanja has multiple snapshots. ReportDate {ReportDate}, ExpectedSnapshotDay {ExpectedSnapshotDay}",
                reportDate, snapshotDay);
            throw new BusinessRuleException(409, "finance.registry_reconciliation");
        }
        return snapshot;
    }

    private static string BuildDailyMetricSource(string codes) => $"""
        Konta AS (
            SELECT konto,
                MIN(CASE WHEN Finrep_BS IN ({codes}) THEN Finrep_BS END) AS Finrep_BS,
                CASE WHEN COUNT(DISTINCT NULLIF(TRIM(Finrep_BS), ''))
                    + MAX(CASE WHEN NULLIF(TRIM(Finrep_BS), '') IS NULL THEN 1 ELSE 0 END) = 1
                    THEN 0 ELSE 1 END AS InvalidMapping
            FROM glava.dbo.kontplan
            GROUP BY konto
            HAVING COUNT(CASE WHEN Finrep_BS IN ({codes}) THEN 1 END) > 0
        ),
        Knjizenja AS (
            SELECT c.Tip, c.Klijent, a.partija, a.konto, a.dindug, a.dinpot
            FROM Klijenti AS c
            JOIN glava.dbo.analstanja AS a ON a.matbroj = c.Klijent
            WHERE c.Tip = 'PL' AND a.datumP = @snapshot
            UNION ALL
            SELECT c.Tip, c.Klijent, a.partija, a.konto, a.dindug, a.dinpot
            FROM Klijenti AS c
            JOIN glava.dbo.analstanja AS a ON a.jmbg = c.Klijent
            WHERE c.Tip = 'FL' AND a.datumP = @snapshot
        ),
        Stavke AS (
            SELECT a.Tip, a.Klijent, NULLIF(TRIM(CONVERT(varchar(128), a.partija)), '') AS Partija,
                k.Finrep_BS, k.InvalidMapping,
                CONVERT(decimal(38,12), a.dindug - a.dinpot) AS Amount
            FROM Knjizenja AS a
            JOIN Konta AS k ON k.konto = a.konto
        )
        """;

    private static void CalculateMonthlyTotals(decimal[] amount)
    {
        amount[9] = amount[..9].Sum();                                      // J: ukupna finansijska imovina
        amount[15] = amount[10..15].Sum();                                  // P: ukupna nefinansijska imovina
        amount[16] = amount[9] + amount[15];                                // Q: bilans izloženost
        amount[17] = amount[9] - amount[7] + amount[10] + amount[11] + amount[12] + amount[14];
        amount[19] = amount[16] - amount[18];                               // T: bilans neto
        amount[22] = amount[20] + amount[21];                               // W: vanbilans ukupno
        amount[24] = amount[22] - amount[23];                               // Y: vanbilans neto
        amount[25] = amount[16] + amount[22];                               // Z: ukupno bilans i vanbilans
        amount[26] = amount[18] + amount[23];                               // AA: ukupno ispravke vrijednosti
        amount[27] = amount[25] - amount[26];                               // AB: neto izloženost
    }

    private static byte[] CreateInternalFinanceWorkbook(MonthlyPartySnapshot snapshot, bool daily)
    {
        using var workbook = new XLWorkbook();
        var name = daily ? ReportWorksheetName("workbook.reports.daily.sheet", "Dnevni izvještaj")
            : ReportWorksheetName("workbook.reports.monthly.sheet", "Interni mjesečni izvještaj");
        var sheet = workbook.Worksheets.Add(name);
        sheet.Style.Font.FontName = "Amalia";
        // MCH "primjer" V/W differ from stored V2 indices. Keep persisted arrays compatible.
        var order = Enumerable.Range(0, InternalMonthlyMetrics.Length).ToArray();
        (order[20], order[21]) = (order[21], order[20]);
        var lastMetric = InternalMonthlyMetrics.Length + 1;
        string[] headers =
        [
            "Datum", .. order.Select(index => InternalMonthlyMetrics[index].Header),
            BackendMessages.Message("workbook.reports.person-type"),
            BackendMessages.Message("workbook.reports.identifier"),
            BackendMessages.Message("workbook.reports.name"),
            BackendMessages.Message("workbook.reports.account")
        ];
        var title = sheet.Range(1, 1, 1, headers.Length).Merge();
        title.FirstCell().Value = name;
        title.Style.Fill.BackgroundColor = XLColor.FromHtml("#1B1B1B");
        title.Style.Font.FontColor = XLColor.White;
        title.Style.Font.FontSize = 20;
        title.Style.Font.Bold = true;
        sheet.Row(1).Height = 38;
        for (var index = 0; index < headers.Length; index++)
            sheet.Cell(2, index + 1).Value = headers[index];
        var header = sheet.Range(2, 1, 2, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Alignment.WrapText = true;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Row(2).Height = 32;
        sheet.Column(1).Width = 14;
        for (var column = 2; column <= lastMetric; column++)
            sheet.Column(column).Width = 21;
        sheet.Column(lastMetric + 1).Width = 18;
        sheet.Column(lastMetric + 2).Width = 25;
        sheet.Column(lastMetric + 3).Width = 36;
        sheet.Column(lastMetric + 4).Width = 20;
        for (var index = 0; index < snapshot.Parties.Count; index++)
        {
            var item = snapshot.Parties[index];
            var row = index + 3;
            sheet.Cell(row, 1).Value = snapshot.Date;
            for (var metric = 0; metric < InternalMonthlyMetrics.Length; metric++)
                sheet.Cell(row, metric + 2).Value = item.Amounts[order[metric]];

            sheet.Cell(row, lastMetric + 1).Value = BackendMessages.Message(item.Type == "FL" ? "workbook.reports.physical" : "workbook.reports.legal");
            sheet.Cell(row, lastMetric + 2).Value = item.Customer;
            sheet.Cell(row, lastMetric + 3).Value = item.Name;
            sheet.Cell(row, lastMetric + 4).Value = string.IsNullOrWhiteSpace(item.Party)
                ? BackendMessages.Message("workbook.reports.no-account") : item.Party;
        }
        if (snapshot.Parties.Count > 0)
        {
            var lastRow = snapshot.Parties.Count + 2;
            sheet.Range(3, 1, lastRow, 1).Style.DateFormat.Format = "dd.mm.yyyy.";
            sheet.Range(3, 2, lastRow, lastMetric).Style.NumberFormat.Format = "#,##0.00";
            sheet.Range(2, 1, lastRow, headers.Length).SetAutoFilter();
        }
        sheet.SheetView.FreezeRows(2);
        WorkbookDropdowns.Apply(workbook, sheet, headers, 2, ReportPersonTypeDropdown(headers[lastMetric]));
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> ReportPersonTypeDropdown(string header) =>
        new Dictionary<string, IReadOnlyList<string>>
        {
            [header] = [BackendMessages.Message("workbook.reports.physical"), BackendMessages.Message("workbook.reports.legal")]
        };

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

    // Regulatory totals come from FinRep. Breach checks need only the key, limit
    // and legacy metadata (currency and active state), not capital or GCC details.
    private async Task<List<ExposureSnapshotRow>> ReadReportLimitsAsync()
    {
        var data = await (from limit in _context.Limiti.AsNoTracking()
            join entity in _context.LegalEntities.AsNoTracking() on limit.LegalEntityId equals entity.Id
            where limit.TipLimita == DL.Entities.Limiti.Limit.LegacyExposureType
            orderby entity.Name, entity.Id
            select new { Key = entity.Matbroj ?? entity.MaticniBroj, limit.OdobreniLimit, limit.Komentar })
            .Take(MaximumFinanceRows + 1).ToListAsync(Cancellation);
        var limits = data.Select(item => ApplyLegacyExposure(new ExposureSnapshotRow
        {
            Matbroj = item.Key, ExposureLimit = item.OdobreniLimit ?? 0
        }, item.Komentar)).OfType<ExposureSnapshotRow>().ToList();
        if (limits.Count > MaximumFinanceRows) throw new BusinessRuleException(503, "report.resource_limit");
        return limits;
    }

    private static int CountBankLimitBreaches(IReadOnlyList<ExposureSnapshotRow> limits,
        IReadOnlyDictionary<(string Type, string Customer), decimal> exposures) =>
        limits.Where(row => row.Currency == "BAM" && !string.IsNullOrWhiteSpace(row.Matbroj))
            .GroupBy(row => row.Matbroj!.Trim(), StringComparer.Ordinal)
            .Count(group => group.Count() == 1 && exposures.TryGetValue(("PL", group.Key), out var exposure)
                && exposure > group.Single().ExposureLimit);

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

    private async Task<byte[]> BuildLimitsExcel(List<LimitExportRow> rows) =>
        RegistryExcelExporter.Create(
            "Limiti",
            ["Naziv", "Rezidentnost", "FBA ID", "Porezni broj", "Matični broj", "Matbroj", "Tip limita", "Odobreni limit", "Maksimalna očekivana utilizacija", "Rok očekivane utilizacije", "Komentar", "Regulatorni kapital", "Osnovni kapital"],
            rows.Select(r => (IReadOnlyList<object?>)
            [r.Naziv, r.IsResident ? "Rezident" : "Nerezident", r.FbaId, r.TaxNumber, r.MaticniBroj, r.Matbroj, r.TipLimita, r.OdobreniLimit, r.MaksimalnaOcekivanaUtilizacija, r.RokOcekivaneUtilizacije, r.Komentar, r.RegulatorniKapital, r.OsnovniKapital]),
            includeTitle: true,
            dropdowns: await WorkbookDropdowns.Load(_context, Cancellation));

    private static byte[] GenerateExposureExcel(List<ExposureSnapshotRow> rows, bool isFinrep, string sheetTitle)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Izvještaj");
        ws.Style.Font.FontName = "Amalia";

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
