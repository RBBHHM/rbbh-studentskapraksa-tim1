using System.Data;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Options;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.BL.Services;

// The approved FINREP view must contain one row per legal customer and report date,
// including every legal member of a GCC (not only members in this registry).
public sealed class LargeExposureOptions
{
    public bool Enabled { get; set; }
    public string ConnectionString { get; set; } = "";
    public string View { get; set; } = "";
    public string Currency { get; set; } = "";
}
public sealed record FinrepExposure(string CustomerKey, string CustomerName, string? GccNumber,
    decimal Gross, decimal ValueAdjustments, decimal Net);
public sealed record ExposureTarget(string? CustomerKey, string? GccNumber);
public sealed record LargeExposureResult(DateTime ReportDate, decimal CoreCapital, decimal GrossExposure,
    decimal ValueAdjustments, decimal NetExposure, decimal Percentage, bool IndividualLarge,
    decimal? GroupNetExposure, decimal? GroupPercentage, bool? GroupLarge, decimal? MemberShare, string? GccNumber)
{
    public bool IsLargeExposure => IndividualLarge || GroupLarge == true;
}

public interface ILargeExposureSource
{
    bool Enabled { get; }
    Task<DateTime?> LatestPeriod(DateTime cutoff, CancellationToken ct);
    Task<IReadOnlyList<FinrepExposure>> Read(DateTime date, IReadOnlyCollection<ExposureTarget> targets, CancellationToken ct);
}

public sealed class SqlLargeExposureSource(IOptions<LargeExposureOptions> options, ILogger<SqlLargeExposureSource> logger) : ILargeExposureSource
{
    public bool Enabled => options.Value.Enabled;
    private static BusinessRuleException Unavailable() => new(503, "finance.source_unavailable");
    private string View()
    {
        var config = options.Value;
        var parts = config.View.Split('.');
        if (!Enabled || config.Currency != "BAM" || string.IsNullOrWhiteSpace(config.ConnectionString) ||
            parts.Length is < 1 or > 3 || parts.Any(p => !Regex.IsMatch(p, "^[A-Za-z_][A-Za-z0-9_]{0,127}$")))
            throw Unavailable();
        return string.Join('.', parts.Select(p => "[" + p + "]"));
    }
    private SqlConnection Connection() => new(new SqlConnectionStringBuilder(options.Value.ConnectionString) { ConnectTimeout = 5 }.ConnectionString);
    public async Task<DateTime?> LatestPeriod(DateTime cutoff, CancellationToken ct)
    {
        var view = View();
        try
        {
            await using var connection = Connection(); await connection.OpenAsync(ct);
            await using var command = connection.CreateCommand(); command.CommandTimeout = 15;
            command.CommandText = $"SELECT MAX(Report_Date) FROM {view} WHERE Report_Date <= @cutoff AND Report_Date = EOMONTH(Report_Date);";
            command.Parameters.Add("@cutoff", SqlDbType.Date).Value = cutoff.Date;
            return await command.ExecuteScalarAsync(ct) is DateTime date ? date.Date : null;
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException)
        {
            logger.LogWarning("FINREP period unavailable. FailureType {FailureType}", error.GetType().Name);
            throw Unavailable();
        }
    }

    public async Task<IReadOnlyList<FinrepExposure>> Read(DateTime date, IReadOnlyCollection<ExposureTarget> targets, CancellationToken ct)
    {
        var view = View();
        var keys = targets.Select(t => t.CustomerKey).Where(ValidKey).Select(k => k!).Distinct(StringComparer.Ordinal).ToArray();
        var groups = targets.Select(t => t.GccNumber).Where(ValidKey).Select(k => k!).Distinct(StringComparer.Ordinal).ToArray();
        if (keys.Length + groups.Length > 20_000) throw Unavailable();
        var rows = new Dictionary<string, FinrepExposure>(StringComparer.Ordinal);
        try
        {
            await using var connection = Connection(); await connection.OpenAsync(ct);
            // One query per batch, with disjoint keys/group predicates. Repeated rows
            // across batches may overlap, but duplicate rows within a batch are invalid.
            foreach (var batch in keys.Select(k => (Key: k, Group: false)).Concat(groups.Select(g => (Key: g, Group: true))).Chunk(500))
            {
                await using var command = connection.CreateCommand(); command.CommandTimeout = 30;
                command.Parameters.Add("@date", SqlDbType.Date).Value = date.Date;
                var predicates = new List<string>();
                for (int i = 0; i < batch.Length; i++)
                {
                    var parameter = "@k" + i;
                    command.Parameters.Add(parameter, SqlDbType.NVarChar, 50).Value = batch[i].Key;
                    predicates.Add((batch[i].Group ? "GccNumber" : "Maticni_broj") + " = " + parameter);
                }
                command.CommandText = $"SELECT TOP (100001) Maticni_broj,Naziv_klijenta,GccNumber,[40007],[40008],[40009] FROM {view} WHERE Report_Date = @date AND ({string.Join(" OR ", predicates)});";
                var seen = new HashSet<string>(StringComparer.Ordinal);
                await using var reader = await command.ExecuteReaderAsync(ct);
                while (await reader.ReadAsync(ct))
                {
                    if (reader.IsDBNull(0) || reader.IsDBNull(1) || reader.IsDBNull(3) || reader.IsDBNull(4) || reader.IsDBNull(5)) throw Unavailable();
                    var key = reader.GetString(0).Trim();
                    var group = reader.IsDBNull(2) ? null : reader.GetString(2).Trim();
                    if (group == "") group = null;
                    if (!ValidKey(key) || (group != null && !ValidKey(group)) || !seen.Add(key) || seen.Count > 100_000)
                        throw Unavailable();
                    var row = new FinrepExposure(key, reader.GetString(1), group, reader.GetDecimal(3), reader.GetDecimal(4), reader.GetDecimal(5));
                    if (rows.TryGetValue(key, out var prior) && prior != row) throw Unavailable();
                    rows[key] = row;
                    if (rows.Count > 100_000) throw Unavailable();
                }
            }
            return rows.Values.ToArray();
        }
        catch (Exception error) when (error is SqlException or InvalidOperationException or ArgumentException or InvalidCastException or OverflowException)
        {
            logger.LogWarning("FINREP exposure unavailable. FailureType {FailureType}", error.GetType().Name);
            throw Unavailable();
        }
    }
    private static bool ValidKey(string? key) => key is { Length: > 0 and <= 50 } && key.All(c => c is >= '0' and <= '9');
}

public sealed class LargeExposureService(ConnectedPartiesDbContext db, ILargeExposureSource source)
{
    public bool Enabled => source.Enabled;

    public async Task<IReadOnlyDictionary<string, LargeExposureResult>> Calculate(
        IReadOnlyCollection<ExposureTarget> targets, DateTime? date, CancellationToken ct)
    {
        if (!Enabled || targets.Count == 0) return new Dictionary<string, LargeExposureResult>();
        date ??= await source.LatestPeriod(new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1).AddDays(-1), ct);
        if (date is null) throw new BusinessRuleException(503, "finance.incomplete_period");
        var capital = await CapitalHistory.AsOf(db, date.Value, ct);
        if (capital is null || capital.CoreCapital <= 0) throw new BusinessRuleException(409, "finance.capital_missing");
        var rows = await source.Read(date.Value, targets, ct);
        return CalculateRows(date.Value, capital.CoreCapital, targets, rows);
    }

    public static IReadOnlyDictionary<string, LargeExposureResult> CalculateRows(DateTime date, decimal capital,
        IReadOnlyCollection<ExposureTarget> targets, IReadOnlyList<FinrepExposure> rows)
    {
        if (capital <= 0) throw new BusinessRuleException(409, "finance.capital_missing");
        if (rows.GroupBy(r => r.CustomerKey, StringComparer.Ordinal).Any(g => g.Count() > 1))
            throw new BusinessRuleException(409, "finance.ambiguous_customer");
        var byKey = rows.ToDictionary(r => r.CustomerKey, StringComparer.Ordinal);
        var totals = rows.Where(r => !string.IsNullOrWhiteSpace(r.GccNumber)).GroupBy(r => r.GccNumber!, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Sum(r => r.Net), StringComparer.Ordinal);
        var result = new Dictionary<string, LargeExposureResult>(StringComparer.Ordinal);
        foreach (var target in targets)
        {
            if (string.IsNullOrWhiteSpace(target.CustomerKey) || !byKey.TryGetValue(target.CustomerKey, out var row)
                || !string.Equals(row.GccNumber, target.GccNumber, StringComparison.Ordinal)) continue;
            decimal? group = row.GccNumber is { } gcc ? totals[gcc] : null;
            // The unrounded amounts determine the threshold: exactly 10% is not large.
            result[row.CustomerKey] = new(date.Date, capital, row.Gross, row.ValueAdjustments, row.Net,
                row.Net / capital * 100m, row.Net > capital / 10m,
                group, group / capital * 100m, group is null ? null : group > capital / 10m,
                group is null or 0 ? null : row.Net / group * 100m, row.GccNumber);
        }
        return result;
    }
}
