using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.BL.Services;

public sealed class FinanceMonthlyOptions
{
    public bool Enabled { get; set; }
    public string ConnectionString { get; set; } = "";
    // Exact approved period->table names; never guess a date suffix from user input.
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
}
public sealed record FinanceExposure(string CustomerKey, decimal BalanceExposure, decimal OffBalanceExposure)
{
    public decimal TotalExposure => checked(BalanceExposure + OffBalanceExposure);
}
public interface IFinanceMonthlySource
{
    bool Enabled { get; }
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
    private static BusinessRuleException Unavailable() => new(503, "finance.source_unavailable");
    private static string Identifier(string value)
    {
        var parts = value.Split('.');
        if (parts.Length is < 1 or > 3 || parts.Any(part => !Regex.IsMatch(part, "^[A-Za-z_][A-Za-z0-9_]{0,127}$", RegexOptions.CultureInvariant))) throw Unavailable();
        return string.Join('.', parts.Select(part => "[" + part + "]"));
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
        var inOffBalance = $"{code} IN ({OffBalanceCodes}) AND {fba} <> '720'";
        // SUM ignores nulls, so surface a missing input on any included line explicitly.
        static string Sum(string condition, string amount) =>
            $"CASE WHEN COUNT_BIG(CASE WHEN {condition} AND {amount} IS NULL THEN 1 END) > 0 THEN NULL " +
            $"ELSE SUM(CASE WHEN {condition} THEN {amount} ELSE 0 END) END";
        return $"SELECT {customer},{Sum(inBalance, amount)},{Sum(inOffBalance, amount)} " +
            $"FROM {table} {where} GROUP BY {customer};";
    }

    public async Task<IReadOnlyList<FinanceExposure>> Read(int year, int month, IReadOnlyCollection<string> customers, CancellationToken ct)
    {
        if (year is < 2000 or > 9999 || month is < 1 or > 12) throw new BusinessRuleException(400, "report.invalid_period");
        if (!Settings.IsConfigured)
            throw new BusinessRuleException(503, "finance.source_not_configured");
        if (!Settings.MonthlyTables.TryGetValue($"{year:D4}-{month:D2}", out var configuredTable) || string.IsNullOrWhiteSpace(configuredTable))
            throw new BusinessRuleException(409, "finance.period_not_configured");
        var table = Identifier(configuredTable); var key = Identifier(Settings.CustomerKeyColumn);
        var raw = !string.IsNullOrWhiteSpace(Settings.AmountColumn);
        if (customers.Count > 20_000 || customers.Any(customer => string.IsNullOrWhiteSpace(customer) || customer.Length > 50 || customer.Any(character => character is < '0' or > '9')))
            throw Unavailable();
        var rows = new Dictionary<string, FinanceExposure>(StringComparer.Ordinal); var keys = customers.Distinct(StringComparer.Ordinal).ToArray();
        try
        {
            var connectionOptions = new SqlConnectionStringBuilder(Settings.ConnectionString) { ConnectTimeout = 5 };
            await using var connection = new SqlConnection(connectionOptions.ConnectionString); await connection.OpenAsync(ct);
            foreach (var batch in keys.Chunk(500))
            {
                await using var command = connection.CreateCommand(); command.CommandTimeout = 15;
                var names = batch.Select((_, index) => "@customer" + index).ToArray();
                command.CommandText = BuildSelect(table, key, names, raw);
                for (var index = 0; index < batch.Length; index++) command.Parameters.Add(names[index], SqlDbType.NVarChar, 50).Value = batch[index];
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    if (reader.IsDBNull(0) || reader.IsDBNull(1) || reader.IsDBNull(2)) throw Unavailable();
                    var customer = reader.GetString(0).Trim();
                    var row = new FinanceExposure(customer, reader.GetDecimal(1), reader.GetDecimal(2));
                    if (decimal.Round(row.BalanceExposure, 2) != row.BalanceExposure || decimal.Round(row.OffBalanceExposure, 2) != row.OffBalanceExposure)
                        throw Unavailable(); // No unapproved rounding policy for bank source values.
                    _ = row.TotalExposure;
                    if (!rows.TryAdd(customer, row)) throw new BusinessRuleException(409, "finance.ambiguous_customer");
                }
            }
            if (keys.Any(customer => !rows.ContainsKey(customer))) throw Unavailable();
            return keys.Select(customer => rows[customer]).ToArray();
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException or InvalidCastException or OverflowException)
        {
            logger.LogWarning("Finance monthly source unavailable. FailureType {FailureType}", error.GetType().Name); throw Unavailable();
        }
    }
}
