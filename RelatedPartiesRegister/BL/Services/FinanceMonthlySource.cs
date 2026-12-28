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
        try
        {
            var dates = await CoreDatesAsync(connection, table, field, ct);
            if (dates.TryGetValue(date, out var raw)) return new(table, $"AND {field} = @coreDate", raw);
        }
        catch (SqlException error) when (error.Number == 208) { } // Core may be between publications; try the exact historical snapshot.
        if (!daily) return null;
        return await ResolveDailyHistoryAsync(connection, "FinRep_db", date, ct);
    }

    // Only the exact calendar-approved day is eligible. Never pick the latest available table.
    internal async Task<CorePeriod> ResolveDailyHistoryAsync(SqlConnection connection, string database,
        DateOnly date, CancellationToken ct)
    {
        var db = SqlFinanceMonthlySource.Identifier(database);
        var suffix = date.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        // Try the two approved exact names directly. Object Explorer/catalog visibility is not a prerequisite for SELECT.
        var field = SqlFinanceMonthlySource.Identifier(DailyCoreDateColumn);
        var available = new List<(string Table, Dictionary<DateOnly, string> Dates)>();
        foreach (var name in new[] { "Bilans_Stanja_Dnevni_" + suffix, "Bilans_Stanja_Dnevni" + suffix })
        {
            var table = $"{db}.[DailyHistory].{SqlFinanceMonthlySource.Identifier(name)}";
            try
            {
                available.Add((table, await CoreDatesAsync(connection, table, field, ct)));
            }
            catch (SqlException error) when (error.Number == 208) { } // Exact object absent.
        }

        if (available.Count == 0)
            throw new BusinessRuleException(503, "finance.daily_snapshot");
        if (available.Count != 1)
            throw new BusinessRuleException(409, "finance.registry_reconciliation");
        var snapshot = available[0];
        if (!snapshot.Dates.TryGetValue(date, out var raw))
            throw new BusinessRuleException(503, "finance.daily_snapshot");
        return new(snapshot.Table, $"AND {field} = @coreDate", raw);
    }

    public string ConnectionString { get; set; } = "";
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
        SqlConnectionStringBuilder options;
        try { options = new SqlConnectionStringBuilder(ConnectionString); }
        catch (ArgumentException) { throw new FinanceSqlConfigurationException("InvalidConnectionString"); }

        // Finance sources use a dedicated SQL login, not the OCP process identity.
        // Integrated Security would otherwise take precedence over the supplied SQL credentials.
        if (options.Authentication is not (SqlAuthenticationMethod.NotSpecified or SqlAuthenticationMethod.SqlPassword))
            throw new FinanceSqlConfigurationException("UnsupportedAuthentication");
        if (string.IsNullOrWhiteSpace(options.UserID) || string.IsNullOrEmpty(options.Password))
            throw new FinanceSqlConfigurationException("MissingSqlCredentials");
        if (string.IsNullOrWhiteSpace(options.DataSource))
            throw new FinanceSqlConfigurationException("MissingDataSource");

        options.IntegratedSecurity = false;
        options.PersistSecurityInfo = false;
        options.ConnectTimeout = 5;
        options.Encrypt = true;
        // Preserve the existing finance compatibility policy; certificate trust is a separate concern.
        options.TrustServerCertificate = true;
        if (!string.IsNullOrWhiteSpace(database))
            options.InitialCatalog = database;
        return options;
    }

    internal async Task<SqlConnection> OpenConnectionAsync(ILogger logger, string operation, CancellationToken ct,
        string? database = null)
    {
        SqlConnection? connection = null;
        try
        {
            ct.ThrowIfCancellationRequested();
            connection = new SqlConnection(ConnectionOptions(database).ConnectionString);
            await connection.OpenAsync(ct);
            return connection;
        }
        catch (Exception error)
        {
            if (connection is not null) await connection.DisposeAsync();
            ct.ThrowIfCancellationRequested();
            FinanceSqlDiagnostics.LogOpenFailure(logger, operation, error);
            throw;
        }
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
    Task<IReadOnlyList<FinanceExposure>> ReadForFba(int year, int month, IReadOnlyCollection<string> customers, CancellationToken ct) =>
        Read(year, month, customers, ct);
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
    internal const int MonthlyQueryTimeoutSeconds = 90;
    internal static bool IsQueryTimeout(SqlException? sql) =>
        sql is not null && sql.Errors.Cast<SqlError>().Any(error => error.Number == -2);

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
                await using var connection = await Settings.OpenConnectionAsync(logger, "PeriodDiscovery", ct);
                if (!string.IsNullOrWhiteSpace(Settings.MonthlyCoreDateColumn))
                {
                    phase = "ReadCorePeriods";
                    var field = Identifier(Settings.MonthlyCoreDateColumn);
                    try
                    {
                        var dates = await Settings.CoreDatesAsync(connection, FinanceMonthlyOptions.MonthlyCore, field, ct);
                        foreach (var day in dates.Keys)
                            if (day.Year >= 2000 && day < today && day.Day == DateTime.DaysInMonth(day.Year, day.Month))
                                periods.Add(day.ToString("yyyy-MM", CultureInfo.InvariantCulture));
                    }
                    catch (SqlException error) when (error.Number == 208 && Settings.DiscoverArchive) { }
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
                var hasReadableArchive = false;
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
                    {
                        hasReadableArchive = true;
                        periods.Add(batch[readable.GetInt32(0)].Period);
                    }
                }
                // Metadata is an optimization only. When it returns no archive objects,
                // probe a bounded set of exact completed month-end names by direct SELECT.
                if (!hasReadableArchive)
                {
                    phase = "ProbeRecentArchivePeriods";
                    var currentMonth = new DateOnly(today.Year, today.Month, 1);
                    for (var offset = 1; offset <= 12; offset++)
                    {
                        var month = currentMonth.AddMonths(-offset);
                        var monthEnd = new DateOnly(month.Year, month.Month, DateTime.DaysInMonth(month.Year, month.Month));
                        var table = Identifier(Settings.ResolveMonthlyTable(monthEnd));
                        if (await CanSelectTableAsync(connection, table, ct))
                            periods.Add(month.ToString("yyyy-MM", CultureInfo.InvariantCulture));
                    }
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

    // Compile an actual SELECT against the configured exact identifier, not OBJECT_ID.
    // A missing object is different from a permission, connectivity or schema failure.
    internal static async Task<bool> CanSelectTableAsync(SqlConnection connection, string table, CancellationToken ct)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = $"SELECT TOP (0) 1 FROM {table};";
        try
        {
            await command.ExecuteScalarAsync(ct);
            return true;
        }
        catch (SqlException error) when (error.Number == 208) { return false; }
    }

    internal static async Task EnsureMonthlyTableAsync(SqlConnection connection, string table, CancellationToken ct)
    {
        if (!await CanSelectTableAsync(connection, table, ct))
            throw new BusinessRuleException(409, "finance.period_not_configured");
    }

    // An archive can be a heap today and indexed tomorrow. Metadata is optional:
    // if a SELECT-only login cannot see indexes, use the bounded one-scan plan.
    internal static async Task<bool> HasLeadingClientIndexAsync(SqlConnection connection, string table,
        string key, CancellationToken ct)
    {
        var parts = table.Split('.');
        var temporary = table.StartsWith('#');
        var catalog = temporary ? "tempdb." : parts.Length == 3 ? Identifier(parts[0].Trim('[', ']')) + "." : "";
        await using var command = connection.CreateCommand();
        command.CommandTimeout = 5;
        command.CommandText = $"""
            SELECT CONVERT(bit, CASE WHEN EXISTS (
                SELECT 1 FROM {catalog}sys.indexes AS i
                JOIN {catalog}sys.index_columns AS ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id
                JOIN {catalog}sys.columns AS c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
                WHERE i.object_id = OBJECT_ID(@objectName)
                  AND i.type IN (1, 2) AND i.is_disabled = 0 AND i.is_hypothetical = 0
                  AND i.has_filter = 0 AND ic.key_ordinal = 1 AND c.name = @key
            ) THEN 1 ELSE 0 END);
            """;
        command.Parameters.Add("@objectName", SqlDbType.NVarChar, 776).Value = temporary ? "tempdb.." + table : table;
        command.Parameters.Add("@key", SqlDbType.NVarChar, 128).Value = key;
        try
        {
            return await command.ExecuteScalarAsync(ct) is true;
        }
        catch (SqlException error) when (!ct.IsCancellationRequested && (error.Number is 229 or 297 or -2))
        {
            // Lack of metadata permission or a slow catalog must not block the report.
            return false;
        }
    }

    // One key per validated person. Monthly archive heaps may lack a client index.
    // Build the hash table on the small input, then retain only matching balances.
    // SQL equality ignores trailing blanks. LTRIM keeps leading zeroes intact.
    internal static string MatchBalancesSql(string table, string key, bool typed, string columns, string? period,
        bool preferSingleScan = false)
    {
        var fields = typed
            ? "Tip varchar(2) '$.Type', Klijent varchar(50) '$.Customer'"
            : "Klijent varchar(50) '$'";
        var type = typed ? "Tip" : "CAST('' AS varchar(2))";
        // Monthly archive heaps make a nested-loops plan especially expensive: each
        // padded lookup key can trigger another full scan. Hash the small native-key
        // lookup and scan the source once; keep the existing strategy for other reports.
        var lookupIndex = preferSingleScan ? "" : "CREATE NONCLUSTERED INDEX IX_ReportLookup ON #Lookup (LookupKey);";
        var lookupJoin = preferSingleScan ? "INNER HASH JOIN" : "INNER JOIN";
        return $"""
            SET NOCOUNT ON;
            SELECT Klijent, {type} AS Tip INTO #ReportClients
            FROM OPENJSON(@customers) WITH ({fields});

            -- Inherit source types, including the client key collation. No permanent objects.
            SELECT TOP (0) c.Klijent, c.Tip, {columns}
            INTO #MatchedBalances FROM #ReportClients c CROSS JOIN {table} a;

            -- Read the exact key type and collation from an empty local projection.
            -- This works even when metadata for the source object is hidden.
            SELECT TOP (0) c.Klijent, c.Tip, a.{key} AS LookupKey
            INTO #Lookup FROM #ReportClients c CROSS JOIN {table} a;

            DECLARE @width int;
            SELECT @width = CASE
                WHEN system_type_id IN (167, 175) THEN max_length
                WHEN system_type_id IN (231, 239) THEN max_length / 2
                ELSE NULL END
            FROM tempdb.sys.columns
            WHERE object_id = OBJECT_ID(N'tempdb..#Lookup') AND name = N'LookupKey';

            IF @width BETWEEN 1 AND 64 AND (SELECT COUNT(*) FROM #ReportClients) <= 32
            BEGIN
                -- Build padded keys only on the small registry side. Preserve the
                -- native type so an existing source index can be used without conversion.
                WITH Digit(n) AS (SELECT n FROM (VALUES (0),(1),(2),(3),(4),(5),(6),(7)) v(n))
                INSERT #Lookup (Klijent, Tip, LookupKey)
                SELECT c.Klijent, c.Tip, REPLICATE(' ', x.n + 8*y.n) + c.Klijent
                FROM #ReportClients c CROSS JOIN Digit x CROSS JOIN Digit y
                WHERE x.n + 8*y.n <= @width - DATALENGTH(c.Klijent);

                {lookupIndex}

                INSERT #MatchedBalances
                SELECT c.Klijent, c.Tip, {columns}
                FROM #Lookup c {lookupJoin} {table} a ON a.{key} = c.LookupKey
                WHERE 1 = 1 {period}
                OPTION (RECOMPILE);
            END
            ELSE
            BEGIN
                INSERT #MatchedBalances
                SELECT c.Klijent, c.Tip, {columns}
                FROM #ReportClients AS c
                INNER HASH JOIN {table} AS a ON c.Klijent = LTRIM(a.{key}) COLLATE DATABASE_DEFAULT
                WHERE 1 = 1 {period}
                OPTION (RECOMPILE);
            END;
            """;
    }

    internal const int SmallClientScanLimit = 32;
    internal sealed record SmallClientScan(string CustomerSql, string TypeSql, string FilterSql);

    // For small registries on unindexed sources, filter directly on the finance rows.
    // CASE returns the original registry key/type, preserving the old join semantics
    // for leading spaces, leading zeroes and the database's comparison collation.
    // Only parameter names are generated; no customer identifiers enter the SQL text.
    internal static SmallClientScan? BindSmallClientScan(SqlCommand command,
        IReadOnlyList<(string Customer, string? Type)> clients)
    {
        if (clients.Count is 0 or > SmallClientScanLimit)
            return null;

        const string customer = "LTRIM(a.[Maticni_broj]) COLLATE DATABASE_DEFAULT";
        var names = new List<string>(clients.Count);
        var customerCases = new List<string>(clients.Count);
        var typeCases = new List<string>(clients.Count);
        for (var i = 0; i < clients.Count; i++)
        {
            var name = $"@scanClient{i}";
            command.Parameters.Add(name, SqlDbType.VarChar, 50).Value = clients[i].Customer;
            names.Add(name);
            customerCases.Add($"WHEN {name} THEN {name}");
            if (clients[i].Type is { } type)
            {
                var typeName = $"@scanType{i}";
                command.Parameters.Add(typeName, SqlDbType.VarChar, 2).Value = type;
                typeCases.Add($"WHEN {name} THEN {typeName}");
            }
        }

        return new($"CASE {customer} {string.Join(" ", customerCases)} END",
            typeCases.Count == 0 ? "CAST(NULL AS varchar(2))" : $"CASE {customer} {string.Join(" ", typeCases)} END",
            $"{customer} IN ({string.Join(", ", names)})");
    }

    private string BuildSelect(string table, string key, bool raw, (string Balance, string OffBalance) codes, string? period, string overlap, bool preferSingleScan, SmallClientScan? smallScan)
    {
        var customer = $"LTRIM(RTRIM(CONVERT(nvarchar(50),{key})))";
        var where = $"WHERE {customer} IN (SELECT [value] FROM OPENJSON(@customers) WITH ([value] nvarchar(50) '$')) {period}";
        if (!raw)
            return $"SELECT {customer},{Identifier(Settings.BalanceColumn)},{Identifier(Settings.OffBalanceColumn)} FROM {table} {where};";

        var setup = "";
        if (key.Equals("[Maticni_broj]", StringComparison.OrdinalIgnoreCase))
        {
            var columns = string.Join(", ", new[] { Settings.AmountColumn, Settings.FinrepCodeColumn, Settings.FbaCodeColumn }
                .Select(column => "a." + Identifier(column)));
            if (preferSingleScan)
            {
                // A bounded direct IN filter avoids hashing every financial row for small registries.
                setup = smallScan is not null ? $"""
                    WITH MatchedBalances AS (
                        SELECT {smallScan.CustomerSql} AS Klijent, {columns}
                        FROM {table} AS a
                        WHERE {smallScan.FilterSql} {period}
                    )
                    """ : $"""
                    WITH MatchedBalances AS (
                        SELECT c.Klijent, {columns}
                        FROM OPENJSON(@customers) WITH (Klijent varchar(50) '$') AS c
                        INNER HASH JOIN {table} AS a ON c.Klijent = LTRIM(a.{key}) COLLATE DATABASE_DEFAULT
                        WHERE 1 = 1 {period}
                    )
                    """;
                table = "MatchedBalances";
            }
            else
            {
                setup = MatchBalancesSql(table, key, false, columns, period);
                table = "#MatchedBalances";
            }
            customer = "Klijent";
            where = "";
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
        return setup + $"\nSELECT {customer},{balance},{offBalance},COUNT_BIG(CASE WHEN ({overlap}) AND {amount} <> 0 THEN 1 END), " +
            $"COUNT_BIG(CASE WHEN ({offBalancePosition}) AND {classification} IS NULL THEN 1 END) " +
            $"FROM {table} {where} GROUP BY {customer} OPTION (RECOMPILE);";
    }

    public Task<IReadOnlyList<FinanceExposure>> Read(int year, int month, IReadOnlyCollection<string> customers, CancellationToken ct) =>
        ReadExposureAsync(year, month, customers, includeMissingWithZero: false, ct: ct);

    public Task<IReadOnlyList<FinanceExposure>> ReadForFba(int year, int month, IReadOnlyCollection<string> customers, CancellationToken ct) =>
        ReadExposureAsync(year, month, customers, includeMissingWithZero: true, ct: ct);

    private async Task<IReadOnlyList<FinanceExposure>> ReadExposureAsync(int year, int month,
        IReadOnlyCollection<string> customers, bool includeMissingWithZero, CancellationToken ct)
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
            await using var connection = await Settings.OpenConnectionAsync(logger, "MonthlyExposure", ct);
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
                phase = "InspectMonthlyAccessPath";
                var preferSingleScan = raw && key.Equals("[Maticni_broj]", StringComparison.OrdinalIgnoreCase) &&
                    (keys.Length > SmallClientScanLimit || !await HasLeadingClientIndexAsync(connection, table, "Maticni_broj", ct));
                // Keep a bounded SQL deadline and use the caller cancellation token.
                await using var command = connection.CreateCommand();
                command.Parameters.Add("@customers", SqlDbType.NVarChar, -1).Value = System.Text.Json.JsonSerializer.Serialize(keys);
                command.CommandTimeout = MonthlyQueryTimeoutSeconds;
                var smallScan = preferSingleScan
                    ? BindSmallClientScan(command, keys.Select(k => (k, (string?)null)).ToArray())
                    : null;
                logger.LogInformation("Monthly finance exposure access path. ReportDate {ReportDate}, Strategy {Strategy}, Clients {Clients}, TraceId {TraceId}",
                    date, smallScan is not null ? "DirectInFilter" : preferSingleScan ? "SingleScan" : raw && key.Equals("[Maticni_broj]", StringComparison.OrdinalIgnoreCase) ? "IndexedLookup" : "ConfiguredSource",
                    keys.Length, System.Diagnostics.Activity.Current?.TraceId.ToString());
                command.CommandText = BuildSelect(table, key, raw, codes, core?.DatePredicate, overlap, preferSingleScan, smallScan);
                core?.Bind(command);
                phase = "ExecuteExposureQuery";
                await using var reader = await command.ExecuteReaderAsync(ct);
                phase = "ReadExposureRows";
                while (await reader.ReadAsync(ct))
                {
                    if (raw && reader.GetInt64(3) > 0)
                        throw ReportService.AmbiguousInvestment(logger, date.ToDateTime(TimeOnly.MinValue));
                    if (raw && reader.GetInt64(4) > 0)
                        throw new BusinessRuleException(503, "finance.missing_classification");
                    if (reader.IsDBNull(0)) throw new BusinessRuleException(503, "finance.invalid_keys");
                    if (reader.IsDBNull(1) || reader.IsDBNull(2))
                        throw new BusinessRuleException(503, "finance.missing_amount");
                    var customer = reader.GetString(0).Trim();
                    var row = new FinanceExposure(customer, reader.GetDecimal(1), reader.GetDecimal(2));
                    if (decimal.Round(row.BalanceExposure, 2) != row.BalanceExposure || decimal.Round(row.OffBalanceExposure, 2) != row.OffBalanceExposure)
                        throw Unavailable(); // No unapproved rounding policy for bank source values.
                    _ = row.TotalExposure;
                    if (!rows.TryAdd(customer, row)) throw new BusinessRuleException(409, "finance.ambiguous_customer");
                }
            }
            var missing = keys.Count(customer => !rows.ContainsKey(customer));
            if (missing > 0)
            {
                logger.LogWarning("FinRep client match incomplete. Period {Period}, Source {Source}, Requested {Requested}, Missing {Missing}, ElapsedMs {ElapsedMs}, TraceId {TraceId}",
                    date, table, keys.Length, missing, started.ElapsedMilliseconds, System.Diagnostics.Activity.Current?.TraceId.ToString());
                if (!includeMissingWithZero)
                    throw new BusinessRuleException(503, "finance.missing_clients");

                // If every requested client is missing, confirm the source actually contains the period.
                if (rows.Count == 0)
                {
                    phase = "VerifyNonEmptyBalancePeriod";
                    await using var check = connection.CreateCommand();
                    check.CommandText = $"SELECT TOP (1) 1 FROM {table} WHERE 1 = 1 {core?.DatePredicate}";
                    core?.Bind(check);
                    if (await check.ExecuteScalarAsync(ct) is null)
                        throw new BusinessRuleException(503, "finance.incomplete_period");
                }
            }
            return keys.Select(customer => rows.TryGetValue(customer, out var exposure)
                ? exposure
                : new FinanceExposure(customer, 0m, 0m)).ToArray();
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException or InvalidCastException or OverflowException)
        {
            var sql = error as SqlException;
            logger.LogWarning("Finance monthly source unavailable. Year {Year}, Month {Month}, Phase {Phase}, FailureType {FailureType}, SqlNumber {SqlNumber}, SqlErrors {SqlErrors}, Clients {Clients}, RowsRead {RowsRead}, ElapsedMs {ElapsedMs}, SqlConnectionId {SqlConnectionId}, TraceId {TraceId}",
                year, month, phase, error.GetType().Name, sql?.Number, sql is null ? null : string.Join(",", sql.Errors.Cast<SqlError>().Select(item => item.Number)), keys.Length, rows.Count, started.ElapsedMilliseconds,
                sql?.ClientConnectionId, System.Diagnostics.Activity.Current?.TraceId.ToString());
            if (IsQueryTimeout(sql) && phase is ("ExecuteExposureQuery" or "ReadExposureRows"))
                throw new BusinessRuleException(503, "finance.query_timeout");
            throw Unavailable();
        }
    }
}
