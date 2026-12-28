using IntegrationTests.Tests.Users;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;

namespace IntegrationTests.Tests.Report;

public sealed class FinanceMonthlySourceSqlTests : IAsyncLifetime
{
    private ConnectedPartiesDbContext _db = null!;
    private FinanceMonthlyOptions _options = null!;
    public async Task InitializeAsync()
    {
        var configured = Environment.GetEnvironmentVariable(SqlServerFactAttribute.Variable); if (string.IsNullOrEmpty(configured)) return;
        var connection = new SqlConnectionStringBuilder(configured) { InitialCatalog = "RBBH_FINANCE_SOURCE_" + Guid.NewGuid().ToString("N") };
        _db = new(new DbContextOptionsBuilder<ConnectedPartiesDbContext>().UseSqlServer(connection.ConnectionString).Options); await _db.Database.EnsureCreatedAsync();
        await _db.Database.ExecuteSqlRawAsync("CREATE TABLE FinanceFixture (Party varchar(50),Balance decimal(18,2) NULL,OffBalance decimal(18,2) NULL); INSERT FinanceFixture VALUES ('001',125.25,74.75),('002',10,20)");
        _options = new() { Enabled = true, ConnectionString = connection.ConnectionString, CustomerKeyColumn = "Party", BalanceColumn = "Balance", OffBalanceColumn = "OffBalance", Currency = "BAM",
            MonthlyTables = new() { ["2026-09"] = "dbo.FinanceFixture" } };
    }
    private SqlFinanceMonthlySource Source() => new(Options.Create(_options), NullLogger<SqlFinanceMonthlySource>.Instance);
    [SqlServerFact]
    public async Task DailyHistoryRequiresExactSuffixAndMatchingRawDate()
    {
        _options.DailyCoreDateColumn = "Datum";
        _options.SingleCoreSnapshot = true;
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            EXEC('CREATE SCHEMA DailyHistory');
            CREATE TABLE DailyHistory.Bilans_Stanja_Dnevni_20261206 (Datum varchar(20));
            INSERT DailyHistory.Bilans_Stanja_Dnevni_20261206 VALUES ('06.12.2026.');
            CREATE TABLE DailyHistory.Bilans_Stanja_Dnevni20261207 (Datum varchar(20));
            INSERT DailyHistory.Bilans_Stanja_Dnevni20261207 VALUES ('2026-12-06');
            """;
        await command.ExecuteNonQueryAsync();
        Task<FinanceMonthlyOptions.CorePeriod> Resolve(int day) =>
            _options.ResolveDailyHistoryAsync(connection, connection.Database, new DateOnly(2026, 12, day), default);
        var period = await Resolve(6);
        Assert.Equal($"[{connection.Database}].[DailyHistory].[Bilans_Stanja_Dnevni_20261206]", period.Table);
        Assert.Equal("06.12.2026.", period.RawDate);
        Assert.Equal("AND [Datum] = @coreDate", period.DatePredicate);
        foreach (var day in new[] { 7, 8 })
            Assert.Equal("finance.daily_snapshot", (await Assert.ThrowsAsync<BusinessRuleException>(() => Resolve(day))).Code);

        command.CommandText = "CREATE TABLE DailyHistory.Bilans_Stanja_Dnevni20261206 (Datum varchar(20));";
        await command.ExecuteNonQueryAsync();
        Assert.Equal("finance.registry_reconciliation", (await Assert.ThrowsAsync<BusinessRuleException>(() => Resolve(6))).Code);
    }

    [SqlServerFact]
    public async Task SnapshotModePreservesRawDateAndMultiPeriodModeReadsBothDates()
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "CREATE TABLE #Dates (Datum varchar(20)); INSERT #Dates VALUES ('2026-11-30'),('2026-11-30');";
        await command.ExecuteNonQueryAsync();
        _options.SingleCoreSnapshot = true;
        var dates = await _options.CoreDatesAsync(connection, "#Dates", "[Datum]", default);
        Assert.Equal("2026-11-30", dates[new DateOnly(2026, 11, 30)]);
        _options.SingleCoreSnapshot = false;
        command.CommandText = "INSERT #Dates VALUES ('2026-10-31');";
        await command.ExecuteNonQueryAsync();
        Assert.Equal(2, (await _options.CoreDatesAsync(connection, "#Dates", "[Datum]", default)).Count);
    }

    [SqlServerFact]
    public async Task ExactPeriodAndDocumentedSumPreserveDecimalValuesAndBatchOverFiveHundredKeys()
    {
        var rows = await Source().Read(2026, 9, new[] { "001", "002" }, default); Assert.Equal(200, rows[0].TotalExposure); Assert.Equal(30, rows[1].TotalExposure);
        await _db.Database.ExecuteSqlRawAsync("INSERT FinanceFixture SELECT TOP (501) CONVERT(varchar(50),ROW_NUMBER() OVER (ORDER BY object_id) + 1000),1,2 FROM sys.all_objects");
        var keys = Enumerable.Range(1001, 501).Select(value => value.ToString()).ToArray();
        var batch = await Source().Read(2026, 9, keys, default); Assert.Equal(501, batch.Count); Assert.All(batch, row => Assert.Equal(3, row.TotalExposure));
    }
    [SqlServerFact]
    public async Task DiscoversRealMonthEndsAndReadsNewPeriodsWithoutAnExplicitMapping()
    {
        _options.MonthlyTables.Clear();
        _options.ArchiveSchema = "dbo";
        _options.ArchiveTablePrefix = "FinanceSnapshot_";
        await _db.Database.ExecuteSqlRawAsync("""
            SELECT * INTO dbo.FinanceSnapshot_20000229 FROM dbo.FinanceFixture;
            SELECT * INTO dbo.FinanceSnapshot_20000330 FROM dbo.FinanceFixture;
            SELECT * INTO dbo.FinanceSnapshot_20000430 FROM dbo.FinanceFixture;
            SELECT * INTO dbo.FinanceSnapshotX20000531 FROM dbo.FinanceFixture;
            """);

        Assert.Equal(new[] { "2000-04", "2000-02" }, await Source().ListPeriods(default));
        var rows = await Source().Read(2000, 2, ["001"], default);
        Assert.Equal(new FinanceExposure("001", 125.25m, 74.75m), Assert.Single(rows));
        var missing = await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2000, 3, ["001"], default));
        Assert.Equal("finance.period_not_configured", missing.Code);
    }

    [SqlServerFact]
    public async Task RecentArchiveSelectWorksWithoutSysTablesEntry()
    {
        _options.MonthlyTables.Clear();
        _options.ArchiveSchema = "dbo";
        _options.ArchiveTablePrefix = "FinanceSnapshot_";
        var today = DateTime.UtcNow.Date;
        var monthEnd = new DateTime(today.Year, today.Month, 1).AddDays(-1);
        var suffix = monthEnd.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        await _db.Database.ExecuteSqlRawAsync($"CREATE VIEW dbo.FinanceSnapshot_{suffix} AS SELECT Party, Balance, OffBalance FROM dbo.FinanceFixture;");
        Assert.Equal(new[] { monthEnd.ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture) }, await Source().ListPeriods(default));
        Assert.Equal(new FinanceExposure("001", 125.25m, 74.75m), Assert.Single(await Source().Read(monthEnd.Year, monthEnd.Month, ["001"], default)));
    }

    [SqlServerFact]
    public async Task RawFinrepRowsUseApprovedGrossComponentsWithoutDoubleCountingOrNetting()
    {
        await _db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE FinrepFixture (Maticni_broj varchar(50), Finrep_Bs varchar(7), FBA_BS varchar(3), saldo decimal(18,2) NULL);
            INSERT FinrepFixture VALUES
                ('001', '1020100', '100', 100.25), ('001', '1020105', '100', -5.25),
                ('001', '1020106', '100', 2), ('001', '1120100', '100', 9),
                ('001', '1010202', '100', 1), ('001', '1010201', '100', 700),
                ('001', '1040100', '100', 300), ('001', '1080100', '100', 400),
                ('001', '1070300', '100', 500),
                ('001', '4010100', '100', 20), ('001', '4010103', '100', 3),
                ('001', '4010103', '720', 999), ('001', '2080100', '100', 12),
                ('002', '4010100', '100', NULL), ('003', '9999999', '100', 1),
                ('004', '4010100', NULL, 55), ('005', '4010100', ' ', 66);
            """);
        _options.MonthlyTables["2026-09"] = "dbo.FinrepFixture";
        _options.CustomerKeyColumn = "Maticni_broj";
        _options.AmountColumn = "saldo";

        var rows = await Source().Read(2026, 9, ["001", "003"], default);

        Assert.Equal(new FinanceExposure("001", 107, 23), rows[0]);
        Assert.Equal(new FinanceExposure("003", 0, 0), rows[1]);
        var fba = await Source().ReadForFba(2026, 9, ["001", "999"], default);
        Assert.Equal(new FinanceExposure("001", 107, 23), fba[0]);
        Assert.Equal(new FinanceExposure("999", 0, 0), fba[1]);
        var largeKeys = new[] { "001" }.Concat(Enumerable.Range(1000, 32).Select(i => i.ToString())).ToArray();
        var large = await Source().ReadForFba(2026, 9, largeKeys, default);
        Assert.Equal(fba[0], large[0]);
        Assert.Equal(33, large.Count);
        Assert.All(large.Skip(1), item => Assert.Equal(0m, item.TotalExposure));
        var amount = await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, ["002"], default));
        Assert.Equal(503, amount.Status);
        Assert.Equal("finance.missing_amount", amount.Code);
        Assert.Equal("finance.missing_clients", (await Assert.ThrowsAsync<BusinessRuleException>(
            () => Source().Read(2026, 9, ["001", "999"], default))).Code);
        foreach (var key in new[] { "004", "005" })
        {
            var classification = await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, [key], default));
            Assert.Equal(503, classification.Status);
            Assert.Equal("finance.missing_classification", classification.Code);
        }
        await _db.Database.ExecuteSqlRawAsync("CREATE INDEX IX_FinrepFixture_Client ON FinrepFixture(Maticni_broj)");
        var indexed = await Source().ReadForFba(2026, 9, ["001", "999"], default);
        Assert.Equal(fba.ToArray(), indexed.ToArray());
    }

    [SqlServerFact]
    public async Task FbaIncludesMissingClientsWithZeroOnlyForAPopulatedPeriod()
    {
        var source = Source();
        var rows = await source.ReadForFba(2026, 9, ["001", "999", "002"], default);
        Assert.Equal(new FinanceExposure("001", 125.25m, 74.75m), rows[0]);
        Assert.Equal(new FinanceExposure("999", 0m, 0m), rows[1]);
        Assert.Equal(new FinanceExposure("002", 10m, 20m), rows[2]);
        Assert.Equal(new FinanceExposure("999", 0m, 0m),
            Assert.Single(await source.ReadForFba(2026, 9, ["999"], default)));

        await _db.Database.ExecuteSqlRawAsync("INSERT FinanceFixture VALUES ('003',NULL,20)");
        Assert.Equal("finance.missing_amount", (await Assert.ThrowsAsync<BusinessRuleException>(
            () => source.ReadForFba(2026, 9, ["003", "999"], default))).Code);
        await _db.Database.ExecuteSqlRawAsync("DELETE FROM FinanceFixture");
        Assert.Equal("finance.incomplete_period", (await Assert.ThrowsAsync<BusinessRuleException>(
            () => source.ReadForFba(2026, 9, ["999"], default))).Code);
    }

    [SqlServerFact]
    public async Task MissingNullDuplicateAndUnmappedPeriodNeverBecomeZeroOrLocalFallback()
    {
        Assert.Equal(503, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, new[] { "999" }, default))).Status);
        Assert.Equal("finance.period_not_configured",
            (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 8, new[] { "001" }, default))).Code);
        await _db.Database.ExecuteSqlRawAsync("INSERT FinanceFixture VALUES ('003',NULL,20)");
        Assert.Equal(503, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, new[] { "003" }, default))).Status);
        await _db.Database.ExecuteSqlRawAsync("INSERT FinanceFixture VALUES ('001',1,2)");
        Assert.Equal(409, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, new[] { "001" }, default))).Status);
    }
    [SqlServerFact]
    public async Task UnapprovedPrecisionAndCancellationAreNotHiddenOrRounded()
    {
        await _db.Database.ExecuteSqlRawAsync("ALTER TABLE FinanceFixture ALTER COLUMN Balance decimal(18,3) NULL; INSERT FinanceFixture VALUES ('003',0.001,20)");
        Assert.Equal(503, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, new[] { "003" }, default))).Status);
        using var cancellation = new CancellationTokenSource(); cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Source().Read(2026, 9, new[] { "001" }, cancellation.Token));
    }

    [SqlServerFact]
    public async Task UnknownCurrencyUnsafeIdentifiersAndUnconfirmedKeyMappingFailClosed()
    {
        _options.Currency = "EUR"; Assert.Equal(503, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, new[] { "001" }, default))).Status);
        _options.Currency = "BAM"; _options.CustomerKeyColumn = ""; Assert.Equal(503, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, new[] { "001" }, default))).Status);
        _options.CustomerKeyColumn = "Party"; _options.MonthlyTables["2026-09"] = "FinanceFixture; DROP TABLE FinanceFixture";
        Assert.Equal(503, (await Assert.ThrowsAsync<BusinessRuleException>(() => Source().Read(2026, 9, new[] { "001" }, default))).Status);
    }
    [SqlServerFact]
    public async Task MatchedKeysKeepPaddingLeadingZerosAndPersonTypesSeparate()
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.Parameters.Add("@customers", System.Data.SqlDbType.NVarChar, -1).Value =
            """[{"Type":"PL","Customer":"001"},{"Type":"FL","Customer":"1"}]""";
        command.CommandText = """
            CREATE TABLE #Balances (Maticni_broj varchar(50), Saldo int);
            INSERT #Balances VALUES ('001',1), ('  001 ',2), ('1',4), ('01',8), (NULL,16);
            """ + "\n" + SqlFinanceMonthlySource.MatchBalancesSql("#Balances", "[Maticni_broj]", true, "a.Saldo", null) + "\n" + """
            SELECT Tip, SUM(Saldo), (SELECT COUNT(*) FROM #ReportClients)
            FROM #MatchedBalances GROUP BY Tip ORDER BY Tip;
            """;
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("FL", reader.GetString(0));
        Assert.Equal(4, reader.GetInt32(1));
        Assert.Equal(2, reader.GetInt32(2));
        Assert.True(await reader.ReadAsync());
        Assert.Equal("PL", reader.GetString(0));
        Assert.Equal(3, reader.GetInt32(1));
        Assert.False(await reader.ReadAsync());
    }

    [SqlServerFact]
    public async Task NativeUnicodeLookupUsesCharacterWidthAndPreservesLeadingZeros()
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.Parameters.Add("@customers", System.Data.SqlDbType.NVarChar, -1).Value = """["001","1"]""";
        command.CommandText = """
            CREATE TABLE #Balances (Maticni_broj nvarchar(8), Saldo int);
            CREATE INDEX IX_FixtureKey ON #Balances(Maticni_broj);
            INSERT #Balances VALUES (N'001', 2), (N'    001', 3), (N'001 ', 5), (N'1', 7), (N'01', 99);
            """ + "\n" + SqlFinanceMonthlySource.MatchBalancesSql("#Balances", "[Maticni_broj]", false, "a.Saldo", null) + "\n" + """
            SELECT Klijent, SUM(Saldo) FROM #MatchedBalances GROUP BY Klijent ORDER BY Klijent;
            """;
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("001", reader.GetString(0));
        Assert.Equal(10, reader.GetInt32(1));
        Assert.True(await reader.ReadAsync());
        Assert.Equal("1", reader.GetString(0));
        Assert.Equal(7, reader.GetInt32(1));
        Assert.False(await reader.ReadAsync());
    }

    [SqlServerFact]
    public async Task MonthlyAccessPathOnlyRecognizesUsableLeadingCustomerIndexes()
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE #BalancePath (Datum varchar(10), Maticni_broj varchar(50), Saldo int);
            CREATE INDEX IX_Date ON #BalancePath(Datum, Maticni_broj);
            CREATE INDEX IX_Filtered ON #BalancePath(Maticni_broj) WHERE Saldo > 0;
            """;
        await command.ExecuteNonQueryAsync();
        Assert.False(await SqlFinanceMonthlySource.HasLeadingClientIndexAsync(connection, "#BalancePath", "Maticni_broj", default));
        command.CommandText = "CREATE INDEX IX_Client ON #BalancePath(Maticni_broj) INCLUDE (Saldo);";
        await command.ExecuteNonQueryAsync();
        Assert.True(await SqlFinanceMonthlySource.HasLeadingClientIndexAsync(connection, "#BalancePath", "Maticni_broj", default));
        command.CommandText = "ALTER INDEX IX_Client ON #BalancePath DISABLE;";
        await command.ExecuteNonQueryAsync();
        Assert.False(await SqlFinanceMonthlySource.HasLeadingClientIndexAsync(connection, "#BalancePath", "Maticni_broj", default));
    }

    [SqlServerFact]
    public async Task DirectInFilterPreservesRegistryKeysTypesPeriodAndAmounts()
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        var scan = SqlFinanceMonthlySource.BindSmallClientScan(command,
            new (string Customer, string? Type)[] { ("001", "PL"), ("1", "FL") })!;
        command.Parameters.Add("@coreDate", System.Data.SqlDbType.VarChar, 10).Value = "2026-11-30";
        command.CommandText = $"""
            CREATE TABLE #Balances (Datum varchar(10), Maticni_broj nvarchar(8), Saldo int);
            INSERT #Balances VALUES ('2026-11-30',N'001',2), ('2026-11-30',N' 001 ',3),
                ('2026-11-30',N'1',7), ('2026-11-30',N'01',99),
                ('2026-10-31',N'001',99), ('2026-11-30',NULL,99);
            WITH Matched AS (
                SELECT {scan.TypeSql} AS Tip, {scan.CustomerSql} AS Klijent, a.Saldo
                FROM #Balances a WHERE {scan.FilterSql} AND a.Datum = @coreDate
            )
            SELECT Tip, Klijent, SUM(Saldo) FROM Matched GROUP BY Tip, Klijent ORDER BY Tip
            OPTION (RECOMPILE);
            """;
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("FL", reader.GetString(0));
        Assert.Equal("1", reader.GetString(1));
        Assert.Equal(7, reader.GetInt32(2));
        Assert.True(await reader.ReadAsync());
        Assert.Equal("PL", reader.GetString(0));
        Assert.Equal("001", reader.GetString(1));
        Assert.Equal(5, reader.GetInt32(2));
        Assert.False(await reader.ReadAsync());
    }

    [Fact]
    public void DirectInFilterUsesOnlyBoundParametersAndIsBounded()
    {
        using var command = new SqlCommand();
        var scan = SqlFinanceMonthlySource.BindSmallClientScan(command,
            new (string Customer, string? Type)[] { ("000123", null), ("000456", null) })!;
        Assert.Contains("IN (@scanClient0, @scanClient1)", scan.FilterSql);
        Assert.DoesNotContain("000123", scan.CustomerSql + scan.FilterSql);
        Assert.Equal("000123", command.Parameters["@scanClient0"].Value);
        Assert.Equal(System.Data.SqlDbType.VarChar, command.Parameters["@scanClient0"].SqlDbType);
        Assert.Equal(2, command.Parameters.Count);
        using var large = new SqlCommand();
        Assert.Null(SqlFinanceMonthlySource.BindSmallClientScan(large,
            Enumerable.Range(1, 33).Select(i => (i.ToString(), (string?)null)).ToArray()));
        Assert.Empty(large.Parameters.Cast<SqlParameter>());
    }

    [SqlServerFact]
    public async Task InternalMonthlySingleScanPreservesPeriodCodesAndPaddedClientKeys()
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.Parameters.Add("@customers", System.Data.SqlDbType.NVarChar, -1).Value =
            """[{"Type":"PL","Customer":"001"},{"Type":"FL","Customer":"1"}]""";
        command.Parameters.Add("@coreDate", System.Data.SqlDbType.VarChar, 10).Value = "2026-11-30";
        var matching = SqlFinanceMonthlySource.MatchBalancesSql("#Balances", "[Maticni_broj]", true,
            "a.Partija, a.Saldo", "AND a.Datum = @coreDate AND a.Finrep_Bs IN ('1120101')", preferSingleScan: true);
        Assert.Contains("FROM #Lookup c INNER HASH JOIN", matching);
        Assert.DoesNotContain("CREATE NONCLUSTERED INDEX IX_ReportLookup", matching);
        command.CommandText = """
            CREATE TABLE #Balances (Datum varchar(10), Maticni_broj nvarchar(8), Partija varchar(16), Finrep_Bs varchar(7), Saldo int);
            INSERT #Balances VALUES ('2026-11-30',N'001',NULL,'1120101',2),
                ('2026-11-30',N' 001 ',NULL,'1120101',3), ('2026-11-30',N'001','0005','1120101',5),
                ('2026-11-30',N'1','0005','1120101',7), ('2026-11-30',N'01',NULL,'1120101',99),
                ('2026-10-31',N'001',NULL,'1120101',99), ('2026-11-30',N'001',NULL,'9999999',99);
            """ + "\n" + matching + "\n" + """
            SELECT Tip, Klijent, Partija, SUM(Saldo)
            FROM #MatchedBalances GROUP BY Tip, Klijent, Partija ORDER BY Tip, Klijent, Partija;
            """;
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("FL", reader.GetString(0));
        Assert.Equal("1", reader.GetString(1));
        Assert.Equal(7, reader.GetInt32(3));
        Assert.True(await reader.ReadAsync());
        Assert.Equal("PL", reader.GetString(0));
        Assert.Equal("001", reader.GetString(1));
        Assert.True(reader.IsDBNull(2));
        Assert.Equal(5, reader.GetInt32(3));
        Assert.True(await reader.ReadAsync());
        Assert.Equal("0005", reader.GetString(2));
        Assert.Equal(5, reader.GetInt32(3));
        Assert.False(await reader.ReadAsync());
    }

    [SqlServerFact]
    public async Task ConflictingAmountsCannotCancelBeforeValidationOrLeakFromOtherPeriods()
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.Parameters.Add("@customers", System.Data.SqlDbType.NVarChar, -1).Value = """["001"]""";
        command.Parameters.Add("@coreDate", System.Data.SqlDbType.VarChar, 10).Value = "2026-11-30";
        var overlap = ReportService.OverlapCondition(
            [new("Investments", "'1120101','1120103'"), new("Other", "'1120101','1120103'")], "Finrep_Bs");
        command.CommandText = """
            CREATE TABLE #Balances (Datum varchar(10), Maticni_broj varchar(50), Finrep_Bs nvarchar(7), Saldo int);
            INSERT #Balances VALUES ('2026-11-30','001','1120101',10), ('2026-11-30',' 001','1120101',-10),
                ('2026-11-30','001','1120103',0), ('2026-11-30','001','1120103',5),
                ('2026-11-30','1','1120101',4), ('2026-10-31','001','1120103',7);
            """ + "\n" + SqlFinanceMonthlySource.MatchBalancesSql("#Balances", "[Maticni_broj]", false,
                "a.Finrep_Bs, a.Saldo", "AND Datum = @coreDate") + "\n" + $"""
            SELECT COUNT_BIG(CASE WHEN ({overlap}) AND Saldo <> 0 THEN 1 END) FROM #MatchedBalances;
            """;
        Assert.Equal(3L, (long)(await command.ExecuteScalarAsync())!);
    }

    [SqlServerFact]
    public async Task MissingAccountsStayWithTheirOwnClientAndContributeOnce()
    {
        await using var connection = new SqlConnection(_options.ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.Parameters.Add("@customers", System.Data.SqlDbType.NVarChar, -1).Value =
            """[{"Type":"PL","Customer":"001"},{"Type":"FL","Customer":"1"}]""";
        command.CommandText = """
            CREATE TABLE #Balances (Maticni_broj varchar(50), Partija varchar(50), Saldo int);
            INSERT #Balances VALUES ('001',NULL,10), (' 001 ',' ',3), ('001','0005',7),
                ('1','',5), ('01', NULL, 300);
            """ + "\n" + SqlFinanceMonthlySource.MatchBalancesSql("#Balances", "[Maticni_broj]", true,
                "a.Partija, a.Saldo", null) + "\n" + """
            SELECT Tip, Klijent, NULLIF(TRIM(Partija),''), SUM(Saldo),
                   SUM(SUM(Saldo)) OVER (PARTITION BY Tip, Klijent)
            FROM #MatchedBalances
            GROUP BY Tip, Klijent, NULLIF(TRIM(Partija),'')
            ORDER BY Tip, Klijent, NULLIF(TRIM(Partija),'');
            """;
        await using var reader = await command.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.Equal("1", reader.GetString(1));
        Assert.True(reader.IsDBNull(2));
        Assert.Equal(5, reader.GetInt32(4));
        Assert.True(await reader.ReadAsync());
        Assert.Equal("001", reader.GetString(1));
        Assert.True(reader.IsDBNull(2));
        Assert.Equal(13, reader.GetInt32(3));
        Assert.Equal(20, reader.GetInt32(4));
        Assert.True(await reader.ReadAsync());
        Assert.Equal("0005", reader.GetString(2));
        Assert.Equal(7, reader.GetInt32(3));
        Assert.False(await reader.ReadAsync());
    }

    public async Task DisposeAsync() { if (_db is not null) { await _db.Database.EnsureDeletedAsync(); await _db.DisposeAsync(); } }
}
