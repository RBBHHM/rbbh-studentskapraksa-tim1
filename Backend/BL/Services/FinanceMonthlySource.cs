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
    internal const string BalanceCodes =
        "'1020100','1020101','1020102','1020108','1020105','1020104','1020106','1020110','1020204'," +
        "'1010100','1010200','1010202','1010204','1010300','1010400','1030100','1030101'," +
        "'1010206','1010302','1020200','1020201','1020300','1030200','1020202','1020400','1120100','1120102'";
    internal const string OffBalanceCodes = "'4010100','4010101','4010102','4010104','4010109','4010103','4010105','4010106'";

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

        if (Settings.DiscoverArchive)
        {
            var phase = "OpenConnection";
            try
            {
                var connectionOptions = Settings.ConnectionOptions();
                await using var connection = new SqlConnection(connectionOptions.ConnectionString);
                await connection.OpenAsync(ct);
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

    private string BuildSelect(string table, string key, string[] parameters, bool raw)
    {
        var customer = $"LTRIM(RTRIM(CONVERT(nvarchar(50),{key})))";
        var where = $"WHERE {customer} IN ({string.Join(',', parameters)})";
        if (!raw)
            return $"SELECT {customer},{Identifier(Settings.BalanceColumn)},{Identifier(Settings.OffBalanceColumn)} FROM {table} {where};";

        var amount = $"CONVERT(decimal(38,12),{Identifier(Settings.AmountColumn)})";
        var code = Identifier(Settings.FinrepCodeColumn);
        var fba = Identifier(Settings.FbaCodeColumn);
        var inBalance = $"{code} IN ({BalanceCodes})";
        var offBalancePosition = $"{code} IN ({OffBalanceCodes})";
        var classification = $"NULLIF(TRIM(CONVERT(varchar(32), {fba})), '')";
        var inOffBalance = $"{offBalancePosition} AND {classification} <> '720'";
        // SUM ignores nulls. Surface missing amounts or missing classifications on relevant rows.
        string Sum(string condition, string invalid) =>
            $"CASE WHEN COUNT_BIG(CASE WHEN {invalid} THEN 1 END) > 0 THEN NULL " +
            $"ELSE SUM(CASE WHEN {condition} THEN {amount} ELSE 0 END) END";
        var balance = Sum(inBalance, $"({inBalance}) AND {amount} IS NULL");
        var offBalance = Sum(inOffBalance,
            $"(({inOffBalance}) AND {amount} IS NULL) OR ({offBalancePosition} AND {classification} IS NULL)");
        return $"SELECT {customer},{balance},{offBalance} " +
            $"FROM {table} {where} GROUP BY {customer};";
    }

    public async Task<IReadOnlyList<FinanceExposure>> Read(int year, int month, IReadOnlyCollection<string> customers, CancellationToken ct)
    {
        if (year is < 2000 or > 9999 || month is < 1 or > 12) throw new BusinessRuleException(400, "report.invalid_period");
        if (!Settings.IsConfigured)
            throw new BusinessRuleException(503, "finance.source_not_configured");
        var date = new DateOnly(year, month, DateTime.DaysInMonth(year, month));
        var table = Identifier(Settings.ResolveMonthlyTable(date)); var key = Identifier(Settings.CustomerKeyColumn);
        var raw = !string.IsNullOrWhiteSpace(Settings.AmountColumn);
        if (customers.Count > 20_000 || customers.Any(customer => string.IsNullOrWhiteSpace(customer) || customer.Length > 50 || customer.Any(character => character is < '0' or > '9')))
            throw Unavailable();
        var rows = new Dictionary<string, FinanceExposure>(StringComparer.Ordinal); var keys = customers.Distinct(StringComparer.Ordinal).ToArray();
        var phase = "OpenConnection";
        try
        {
            var connectionOptions = Settings.ConnectionOptions();
            await using var connection = new SqlConnection(connectionOptions.ConnectionString); await connection.OpenAsync(ct);
            phase = "CheckMonthlyTable";
            await EnsureMonthlyTableAsync(connection, table, ct);
            foreach (var batch in keys.Chunk(500))
            {
                await using var command = connection.CreateCommand(); command.CommandTimeout = 15;
                var names = batch.Select((_, index) => "@customer" + index).ToArray();
                command.CommandText = BuildSelect(table, key, names, raw);
                for (var index = 0; index < batch.Length; index++) command.Parameters.Add(names[index], SqlDbType.NVarChar, 50).Value = batch[index];
                phase = "ExecuteExposureQuery";
                await using var reader = await command.ExecuteReaderAsync(ct);
                phase = "ReadExposureRows";
                while (await reader.ReadAsync(ct))
                {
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
            logger.LogWarning("Finance monthly source unavailable. Year {Year}, Month {Month}, Phase {Phase}, FailureType {FailureType}, SqlNumber {SqlNumber}",
                year, month, phase, error.GetType().Name, (error as SqlException)?.Number);
            throw Unavailable();
        }
    }
}
