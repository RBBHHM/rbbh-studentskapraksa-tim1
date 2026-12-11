using System.Data;
using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.BL.Services;

public sealed class FinanceMonthlyOptions
{
    public bool Enabled { get; set; }
    public bool SingleCoreSnapshot { get; set; }
    public bool UseRegisterFilters { get; set; }
    public Dictionary<string, string> FilterColumns { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public string DailyCoreDateColumn { get; set; } = "";
    public string MonthlyCoreDateColumn { get; set; } = "";
    internal bool UseDailyCore => !string.IsNullOrWhiteSpace(DailyCoreDateColumn);

    internal const string MonthlyCore = "[FinRep_db].[Core].[Bilans_Stanja_Mjesecni]";
    internal sealed record CorePeriod(string Table, string DatePredicate, string RawDate)
    {
        internal void Bind(SqlCommand command) =>
            command.Parameters.Add("@coreDate", SqlDbType.VarChar, 64).Value = RawDate;
    }

    // Datum is varchar. Parse distinct values once, then query the original text by equality.
    private static readonly string[] CoreFormats =
        ["yyyyMMdd", "yyyy-MM-dd", "d.M.yyyy", "d.M.yyyy.", "yyyy-MM-dd HH:mm:ss",
         "yyyy-MM-dd HH:mm:ss.FFFFFFF", "yyyy-MM-dd'T'HH:mm:ss", "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF"];

    internal static DateOnly ParseCoreDate(string raw)
    {
        if (raw.Length > 64 || !DateTime.TryParseExact(raw.Trim(), CoreFormats,
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) || parsed.TimeOfDay != TimeSpan.Zero)
            throw new BusinessRuleException(409, "finance.registry_reconciliation");
        return DateOnly.FromDateTime(parsed);
    }

    internal async Task<Dictionary<DateOnly, string>> CoreDatesAsync(SqlConnection connection,
        string table, string field, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        // Core publishes one current snapshot per table. Multi-period installations opt out.
        command.CommandText = SingleCoreSnapshot
            ? $"SELECT TOP (1) {field} FROM {table}"
            : $"SELECT DISTINCT {field} FROM {table}";
        await using var reader = await command.ExecuteReaderAsync(ct);
        var dates = new Dictionary<DateOnly, string>();
        while (await reader.ReadAsync(ct))
        {
            var raw = reader.IsDBNull(0) ? "" : reader.GetString(0);
            if (!dates.TryAdd(ParseCoreDate(raw), raw))
                throw new BusinessRuleException(409, "finance.registry_reconciliation");
        }
        return dates;
    }

    internal async Task<CorePeriod?> ResolveCoreAsync(SqlConnection connection, bool daily, DateOnly date, CancellationToken ct)
    {
        var column = daily ? DailyCoreDateColumn : MonthlyCoreDateColumn;
        if (string.IsNullOrWhiteSpace(column)) return null;
        var table = daily ? "[FinRep_db].[Core].[Bilans_Stanja_Dnevni]" : MonthlyCore;
        var field = SqlFinanceMonthlySource.Identifier(column);
        var dates = await CoreDatesAsync(connection, table, field, ct);
        if (dates.TryGetValue(date, out var raw)) return new(table, $"AND {field} = @coreDate", raw);
        if (daily) throw new BusinessRuleException(503, "finance.incomplete_period");
        return null;
    }

    public string ConnectionString { get; set; } = "";
    public bool? TrustServerCertificate { get; set; }
    public string ArchiveSchema { get; set; } = "";
    public string ArchiveTablePrefix { get; set; } = "";
    public Dictionary<string, string> MonthlyTables { get; set; } = new();
    public string CustomerKeyColumn { get; set; } = "";
    public string BalanceColumn { get; set; } = "Bilans_exponiranost_bez_Ulaganja_sredstava_poreza";
    public string OffBalanceColumn { get; set; } = "VB_Ukupno";
    // Set AmountColumn for raw Finrep rows. Leave empty for an approved pre-aggregated view.
    public string AmountColumn { get; set; } = "";
    public string FinrepCodeColumn { get; set; } = "Finrep_Bs";
    public string FbaCodeColumn { get; set; } = "FBA_BS";
    // Source currency/conversion must be confirmed; the existing global capital model is BAM-only.
    public string Currency { get; set; } = "";

    internal bool IsConfigured => Enabled && !string.IsNullOrWhiteSpace(ConnectionString) && Currency == "BAM";
    internal bool DiscoverArchive => !string.IsNullOrWhiteSpace(ArchiveSchema) && !string.IsNullOrWhiteSpace(ArchiveTablePrefix);

    internal SqlConnectionStringBuilder ConnectionOptions(string? database = null)
    {
        var options = new SqlConnectionStringBuilder(ConnectionString) { ConnectTimeout = 5 };
        if (!string.IsNullOrWhiteSpace(database))
            options.InitialCatalog = database;
        if (TrustServerCertificate is { } trustServerCertificate)
            options.TrustServerCertificate = trustServerCertificate;
        return options;
    }

    internal string ResolveMonthlyTable(DateOnly monthEnd)
    {
        var period = monthEnd.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        if (MonthlyTables.TryGetValue(period, out var configured) && !string.IsNullOrWhiteSpace(configured))
            return configured;
        if (DiscoverArchive)
            return ArchiveSchema + "." + ArchiveTablePrefix + monthEnd.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        throw new BusinessRuleException(409, "finance.period_not_configured");
    }
}
public sealed record FinanceExposure(string CustomerKey, decimal BalanceExposure, decimal OffBalanceExposure)
{
    public decimal TotalExposure => checked(BalanceExposure + OffBalanceExposure);
}
public interface IFinanceMonthlySource
{
    bool Enabled { get; }
    bool IsConfigured => Enabled;
    Task<IReadOnlyList<string>> ListPeriods(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>>([]);
    Task<IReadOnlyList<FinanceExposure>> Read(int year, int month, IReadOnlyCollection<string> customers, CancellationToken ct);
}

/// <summary>Reads the two approved exposure components for the requested monthly snapshot.</summary>
public sealed class SqlFinanceMonthlySource(IOptions<FinanceMonthlyOptions> options, ILogger<SqlFinanceMonthlySource> logger) : IFinanceMonthlySource
{
    // RBBHDT-427, '30 09 2026 registar maticni brojevi', row 121.
    // K + P - I: financial assets excluding investments, plus other non-financial assets.
    internal static (string Balance, string OffBalance) ExposureCodes(ReportService.MonthlyMetric[] metrics)
    {
        // Include gross financial assets except investments, plus other non-financial assets.
        var balance = metrics.Take(9).Where(m => m.Header != "Ulaganja_FV").Append(metrics[14]);
        var offBalance = metrics.Where(m => m.Header is "VB_Potencijalne_obaveze" or "VB_Neiskoristeni_limiti");
        return (string.Join(",", balance.Select(m => m.Codes)), string.Join(",", offBalance.Select(m => m.Codes)));
    }

    private FinanceMonthlyOptions Settings => options.Value;
    public bool Enabled => Settings.Enabled;
    public bool IsConfigured => Settings.IsConfigured;
    private static BusinessRuleException Unavailable() => new(503, "finance.source_unavailable");
    internal static string Identifier(string value)
    {
        var parts = value.Split('.');
        if (parts.Length is < 1 or > 3 || parts.Any(part => !Regex.IsMatch(part, "^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant))) throw Unavailable();
        return string.Join('.', parts.Select(part => "[" + part + "]"));
    }
    public async Task<IReadOnlyList<string>> ListPeriods(CancellationToken ct)
    {
        if (!Settings.IsConfigured) return [];

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var periods = Settings.MonthlyTables
            .Where(entry => !string.IsNullOrWhiteSpace(entry.Value) &&
                DateOnly.TryParseExact(entry.Key + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month) &&
                month.Year >= 2000 && (month.Year < today.Year || (month.Year == today.Year && month.Month < today.Month)))
            .Select(entry => entry.Key).ToHashSet(StringComparer.Ordinal);

        if (Settings.DiscoverArchive || !string.IsNullOrWhiteSpace(Settings.MonthlyCoreDateColumn))
        {
            var phase = "OpenConnection";
            try
            {
                var connectionOptions = Settings.ConnectionOptions();
                await using var connection = new SqlConnection(connectionOptions.ConnectionString);
                await connection.OpenAsync(ct);
                if (!string.IsNullOrWhiteSpace(Settings.MonthlyCoreDateColumn))
                {
                    phase = "ReadCorePeriods";
                    var field = Identifier(Settings.MonthlyCoreDateColumn);
                    var dates = await Settings.CoreDatesAsync(connection, FinanceMonthlyOptions.MonthlyCore, field, ct);
                    foreach (var day in dates.Keys)
                        if (day.Year >= 2000 && day < today && day.Day == DateTime.DaysInMonth(day.Year, day.Month))
                            periods.Add(day.ToString("yyyy-MM", CultureInfo.InvariantCulture));
                }
                if (!Settings.DiscoverArchive)
                    return periods.OrderByDescending(period => period, StringComparer.Ordinal).ToArray();
                phase = "ReadArchiveCatalog";
                var candidates = new List<(string Name, string Period)>();
                await using var command = connection.CreateCommand();
                command.CommandTimeout = 10;
                command.CommandText = """
                    SELECT t.name
                    FROM sys.tables AS t
                    JOIN sys.schemas AS s ON s.schema_id = t.schema_id
                    WHERE s.name = @schema
                      AND t.name LIKE @pattern ESCAPE N'~'
                      AND LEN(t.name) = @nameLength;
                    """;
                command.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = Settings.ArchiveSchema;
                var prefix = Settings.ArchiveTablePrefix;
                var pattern = prefix.Replace("~", "~~").Replace("%", "~%").Replace("_", "~_").Replace("[", "~[");
                command.Parameters.Add("@pattern", SqlDbType.NVarChar, 257).Value = pattern + "%";
                command.Parameters.Add("@nameLength", SqlDbType.Int).Value = prefix.Length + 8;
                await using (var reader = await command.ExecuteReaderAsync(ct))
                {
                    while (await reader.ReadAsync(ct))
                    {
                        var name = reader.GetString(0);
                        if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
                        if (DateOnly.TryParseExact(name[prefix.Length..], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) &&
                            date.Year >= 2000 && date < today && date.Day == DateTime.DaysInMonth(date.Year, date.Month))
                            candidates.Add((name, date.ToString("yyyy-MM", CultureInfo.InvariantCulture)));
                    }
                }

                phase = "CheckArchiveSelectPermission";
                foreach (var batch in candidates.Chunk(500))
                {
                    await using var permission = connection.CreateCommand();
                    permission.CommandTimeout = 10;
                    permission.Parameters.Add("@schema", SqlDbType.NVarChar, 128).Value = Settings.ArchiveSchema;
                    var values = new string[batch.Length];
                    for (var index = 0; index < batch.Length; index++)
                    {
                        var parameter = $"@name{index}";
                        values[index] = $"({index}, {parameter})";
                        permission.Parameters.Add(parameter, SqlDbType.NVarChar, 128).Value = batch[index].Name;
                    }
                    permission.CommandText = $"""
                        SELECT candidate.Ordinal
                        FROM (VALUES {string.Join(", ", values)}) AS candidate(Ordinal, Name)
                        WHERE HAS_PERMS_BY_NAME(QUOTENAME(@schema) + N'.' + QUOTENAME(candidate.Name), 'OBJECT', 'SELECT') = 1;
                        """;
                    await using var readable = await permission.ExecuteReaderAsync(ct);
                    while (await readable.ReadAsync(ct))
                        periods.Add(batch[readable.GetInt32(0)].Period);
                }
            }
            catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException)
            {
                var sql = error as SqlException;
                logger.LogWarning("FinRep archive discovery failed. Phase {Phase}. FailureType {FailureType}. SqlNumber {SqlNumber}. SqlState {SqlState}. SqlConnectionId {SqlConnectionId}. TraceId {TraceId}",
                    phase, error.GetType().Name, sql?.Number, sql?.State, sql?.ClientConnectionId,
                    System.Diagnostics.Activity.Current?.TraceId.ToString());
                throw Unavailable();
            }
        }

        return periods.OrderByDescending(period => period, StringComparer.Ordinal).ToArray();
    }

    internal static async Task EnsureMonthlyTableAsync(SqlConnection connection, string table, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 10;
        command.CommandText = "SELECT OBJECT_ID(@table, 'U'), OBJECT_ID(@table, 'V');";
        command.Parameters.Add("@table", SqlDbType.NVarChar, 776).Value = table;
        await using var result = await command.ExecuteReaderAsync(ct);
        if (!await result.ReadAsync(ct) || (result.IsDBNull(0) && result.IsDBNull(1)))
            throw new BusinessRuleException(409, "finance.period_not_configured");
    }

    // The FinRep source stores client numbers as varchar. Keep the indexed column
    // untouched. Expand leading blanks on the small registry side only. SQL Server
    // already ignores trailing spaces for equality. Inherit the source collation.
    internal static string ClientKeysSql(string table, string key, bool typed)
    {
        var fields = typed
            ? "Tip varchar(2) '$.Type', Klijent varchar(50) '$.Customer'"
            : "Klijent varchar(50) '$'";
        var type = typed ? "Tip" : "CAST('' AS varchar(2))";
        return $"""
            SET NOCOUNT ON;
            SELECT TOP (0) CONVERT(varchar(50), a.{key}) AS LookupKey,
                CAST('' AS varchar(50)) AS Klijent, CAST('' AS varchar(2)) AS Tip
            INTO #ReportClients FROM {table} AS a;

            WITH Digits(n) AS (SELECT n FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7),(8),(9)) d(n)),
            Padding(n) AS (
                SELECT d.n + tens.n FROM Digits d CROSS JOIN (VALUES (0),(10),(20),(30),(40)) tens(n)
            )
            INSERT INTO #ReportClients (LookupKey, Klijent, Tip)
            SELECT REPLICATE(' ', p.n) + Klijent, Klijent, {type}
            FROM OPENJSON(@customers) WITH ({fields}) AS j
            JOIN Padding AS p ON p.n <= 50 - DATALENGTH(j.Klijent);
            CREATE UNIQUE CLUSTERED INDEX IX_ReportClients ON #ReportClients (LookupKey);
            """;
    }

    private string BuildSelect(string table, string key, bool raw, (string Balance, string OffBalance) codes, string? period, string overlap)
    {
        var customer = $"LTRIM(RTRIM(CONVERT(nvarchar(50),{key})))";
        var where = $"WHERE {customer} IN (SELECT [value] FROM OPENJSON(@customers) WITH ([value] nvarchar(50) '$')) {period}";
        if (!raw)
            return $"SELECT {customer},{Identifier(Settings.BalanceColumn)},{Identifier(Settings.OffBalanceColumn)} FROM {table} {where};";

        var indexed = key.Equals("[Maticni_broj]", StringComparison.OrdinalIgnoreCase);
        var setup = indexed ? ClientKeysSql(table, key, false) : "";
        if (indexed)
        {
            customer = "c.Klijent";
            where = $"AS a INNER JOIN #ReportClients AS c ON a.{key} = c.LookupKey WHERE 1=1 {period}";
        }
        var amount = $"CONVERT(decimal(38,12),{Identifier(Settings.AmountColumn)})";
        var code = Identifier(Settings.FinrepCodeColumn);
        var fba = Identifier(Settings.FbaCodeColumn);
        var inBalance = $"{code} IN ({codes.Balance})";
        var offBalancePosition = $"{code} IN ({codes.OffBalance})";
        var classification = $"NULLIF(TRIM(CONVERT(varchar(32), {fba})), '')";
        var inOffBalance = $"{offBalancePosition} AND {classification} <> '720'";
        // SUM ignores nulls. Surface missing amounts or missing classifications on relevant rows.
        string Sum(string condition, string invalid) =>
            $"CASE WHEN COUNT_BIG(CASE WHEN {invalid} THEN 1 END) > 0 THEN NULL " +
            $"ELSE SUM(CASE WHEN {condition} THEN {amount} ELSE 0 END) END";
        var balance = Sum(inBalance, $"({inBalance}) AND {amount} IS NULL");
        var offBalance = Sum(inOffBalance,
            $"(({inOffBalance}) AND {amount} IS NULL) OR ({offBalancePosition} AND {classification} IS NULL)");
        return setup + $"\nSELECT {customer},{balance},{offBalance},COUNT_BIG(CASE WHEN ({overlap}) AND {amount} <> 0 THEN 1 END) " +
            $"FROM {table} {where} GROUP BY {customer} OPTION (RECOMPILE);";
    }

    public async Task<IReadOnlyList<FinanceExposure>> Read(int year, int month, IReadOnlyCollection<string> customers, CancellationToken ct)
    {
        if (year is < 2000 or > 9999 || month is < 1 or > 12) throw new BusinessRuleException(400, "report.invalid_period");
        if (!Settings.IsConfigured)
            throw new BusinessRuleException(503, "finance.source_not_configured");
        var date = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var key = Identifier(Settings.CustomerKeyColumn);
        var raw = !string.IsNullOrWhiteSpace(Settings.AmountColumn);
        if (customers.Count > 20_000 || customers.Any(customer => string.IsNullOrWhiteSpace(customer) || customer.Length > 50 || customer.Any(character => character is < '0' or > '9')))
            throw Unavailable();
        var started = System.Diagnostics.Stopwatch.StartNew();
        var rows = new Dictionary<string, FinanceExposure>(StringComparer.Ordinal); var keys = customers.Distinct(StringComparer.Ordinal).ToArray();
        var phase = "OpenConnection";
        try
        {
            var connectionOptions = Settings.ConnectionOptions();
            await using var connection = new SqlConnection(connectionOptions.ConnectionString); await connection.OpenAsync(ct);
            phase = "ResolveBalancePeriod";
            var core = raw ? await Settings.ResolveCoreAsync(connection, false, date, ct) : null;
            var table = core?.Table ?? Identifier(Settings.ResolveMonthlyTable(date));
            if (core is null) await EnsureMonthlyTableAsync(connection, table, ct);
            phase = "ReadRegisterFilters";
            var metrics = raw ? await ReportService.ReadMetricsAsync(connection, Settings, logger, ct) : null;
            var codes = metrics is null ? (string.Empty, string.Empty) : ExposureCodes(metrics);
            var overlap = metrics is null ? "1 = 0" : ReportService.OverlapCondition(metrics, Identifier(Settings.FinrepCodeColumn));
            if (keys.Length > 0)
            {
                await using var command = connection.CreateCommand(); command.CommandTimeout = 15;
                command.Parameters.Add("@customers", SqlDbType.NVarChar, -1).Value = System.Text.Json.JsonSerializer.Serialize(keys);
                command.CommandText = BuildSelect(table, key, raw, codes, core?.DatePredicate, overlap);
                core?.Bind(command);
                phase = "ExecuteExposureQuery";
                await using var reader = await command.ExecuteReaderAsync(ct);
                phase = "ReadExposureRows";
                while (await reader.ReadAsync(ct))
                {
                    if (raw && reader.GetInt64(3) > 0)
                        throw ReportService.AmbiguousInvestment(logger, date.ToDateTime(TimeOnly.MinValue));
                    if (reader.IsDBNull(0) || reader.IsDBNull(1) || reader.IsDBNull(2))
                        throw new BusinessRuleException(503, "finance.incomplete_period");
                    var customer = reader.GetString(0).Trim();
                    var row = new FinanceExposure(customer, reader.GetDecimal(1), reader.GetDecimal(2));
                    if (decimal.Round(row.BalanceExposure, 2) != row.BalanceExposure || decimal.Round(row.OffBalanceExposure, 2) != row.OffBalanceExposure)
                        throw Unavailable(); // No unapproved rounding policy for bank source values.
                    _ = row.TotalExposure;
                    if (!rows.TryAdd(customer, row)) throw new BusinessRuleException(409, "finance.ambiguous_customer");
                }
            }
            if (keys.Any(customer => !rows.ContainsKey(customer)))
                throw new BusinessRuleException(503, "finance.incomplete_period");
            return keys.Select(customer => rows[customer]).ToArray();
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException or InvalidCastException or OverflowException)
        {
            var sql = error as SqlException;
            logger.LogWarning("Finance monthly source unavailable. Year {Year}, Month {Month}, Phase {Phase}, FailureType {FailureType}, SqlNumber {SqlNumber}, Clients {Clients}, RowsRead {RowsRead}, ElapsedMs {ElapsedMs}, SqlConnectionId {SqlConnectionId}, TraceId {TraceId}",
                year, month, phase, error.GetType().Name, sql?.Number, keys.Length, rows.Count, started.ElapsedMilliseconds,
                sql?.ClientConnectionId, System.Diagnostics.Activity.Current?.TraceId.ToString());
            if (sql?.Number == -2 && phase is ("ExecuteExposureQuery" or "ReadExposureRows"))
                throw new BusinessRuleException(503, "finance.query_timeout");
            throw Unavailable();
        }
    }
}
