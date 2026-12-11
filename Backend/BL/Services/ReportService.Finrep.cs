using System.Data;
using Microsoft.Data.SqlClient;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.BL.Services;

public partial class ReportService
{
    internal sealed record MonthlyMetric(string Header, string Codes, bool Exclude720 = false);

    internal static async Task<MonthlyMetric[]> ReadMetricsAsync(SqlConnection connection,
        FinanceMonthlyOptions settings, ILogger logger, CancellationToken ct)
    {
        if (!settings.UseRegisterFilters) return InternalMonthlyMetrics;

        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT DISTINCT d.Filter_Name, CONVERT(nvarchar(128), d.Leaf_Value)
            FROM FinRep_db.Dimensions.DimensionFilters AS d
            JOIN (
                SELECT DISTINCT FILTER_NAME FROM FinRep_db.Dimensions.FiltersCatalog
                WHERE AliasDescription = 'Related Parties Register'
            ) AS catalog ON catalog.FILTER_NAME = d.Filter_Name;
            """;
        var entries = new List<(string Filter, string Code)>();
        await using var reader = await command.ExecuteReaderAsync(ct);
        while (await reader.ReadAsync(ct))
            entries.Add((reader.IsDBNull(0) ? "" : reader.GetString(0).Trim(),
                reader.IsDBNull(1) ? "" : reader.GetString(1).Trim()));
        return ResolveMetrics(entries, settings, logger);
    }

    // V2 defines the output columns. Only the catalog supplies their active leaf values.
    // A confirmed overlap in the catalog is checked against the actual rows before saving.
    internal static MonthlyMetric[] ResolveMetrics(IEnumerable<(string Filter, string Code)> entries,
        FinanceMonthlyOptions settings, ILogger logger)
    {
        var columns = InternalMonthlyMetrics.Where(m => m.Codes.Length > 0)
            .ToDictionary(m => m.Header, _ => new SortedSet<string>(StringComparer.Ordinal));
        var known = InternalMonthlyMetrics.SelectMany(m => m.Codes.Split(',',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(code => (Code: code.Trim('\''), m.Header))).ToDictionary(x => x.Code, x => x.Header);
        var assigned = new Dictionary<string, string>();
        BusinessRuleException Invalid(string reason, string? filter = null)
        {
            logger.LogError("Invalid Related Parties Register catalog. Reason {Reason}, Filter {Filter}, MappedLeaves {Count}, TraceId {TraceId}",
                reason, filter?.ReplaceLineEndings(" "), assigned.Count, System.Diagnostics.Activity.Current?.TraceId.ToString());
            return new BusinessRuleException(409, "finance.registry_reconciliation");
        }
        foreach (var group in entries.GroupBy(x => x.Filter, StringComparer.OrdinalIgnoreCase))
        {
            var codes = group.Select(x => x.Code).Distinct().ToArray();
            if (string.IsNullOrWhiteSpace(group.Key) || codes.Any(c => c.Length != 7 || !c.All(char.IsAsciiDigit)))
                throw Invalid("InvalidFilterOrLeaf", group.Key);
            if (!settings.FilterColumns.TryGetValue(group.Key, out var header))
            {
                // Without an explicit binding never guess the meaning of a new code.
                if (codes.Any(c => !known.ContainsKey(c))) throw Invalid("UnmappedLeaf", group.Key);
                var targets = codes.Select(c => known[c]).Distinct().ToArray();
                if (targets.Length != 1) throw Invalid("AmbiguousFilter", group.Key);
                header = targets[0];
            }
            if (!columns.TryGetValue(header, out var values)) throw Invalid("UnknownColumn", group.Key);
            foreach (var code in codes)
            {
                if (assigned.TryGetValue(code, out var previous) && previous != header &&
                    !IsPendingInvestment(code, previous, header))
                    throw Invalid("ConflictingLeaf", group.Key);
                if (known.TryGetValue(code, out var expected) && expected != header &&
                    !(code == "1110100" && header == "Ostala_nefinansijska_imovina"))
                    throw Invalid("UnexpectedReclassification", group.Key);
                assigned[code] = header;
                values.Add(code);
            }
        }
        if (columns.Values.Any(c => c.Count == 0)) throw Invalid("MissingComponent", columns.First(c => c.Value.Count == 0).Key);
        return InternalMonthlyMetrics.Select(m => m.Codes.Length == 0 ? m :
            m with { Codes = string.Join(",", columns[m.Header].Select(c => $"'{c}'")) }).ToArray();
    }
    internal static BusinessRuleException AmbiguousInvestment(ILogger logger, DateTime reportDate)
    {
        logger.LogError("FinRep balance has nonzero entries shared by Investments and OtherNon-FinancialAsset. Check 1120101 and 1120103. ReportDate {ReportDate}, TraceId {TraceId}",
            reportDate, System.Diagnostics.Activity.Current?.TraceId.ToString());
        return new BusinessRuleException(409, "finance.registry_reconciliation");
    }

    private static bool IsPendingInvestment(string code, string first, string second) =>
        (code is "1120101" or "1120103") &&
        (first is "Ulaganja_u_zavisna_drustva" or "Ostala_nefinansijska_imovina") &&
        (second is "Ulaganja_u_zavisna_drustva" or "Ostala_nefinansijska_imovina");

    // Only approved seven-digit literals reach Codes. Do not block unrelated clients.
    internal static string OverlapCondition(MonthlyMetric[] metrics, string column)
    {
        var duplicate = metrics.SelectMany(m => m.Codes.Split(',',
            StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .GroupBy(c => c).Where(g => g.Count() > 1).Select(g => g.Key).Order().ToArray();
        return duplicate.Length == 0 ? "1 = 0" : $"{column} IN ({string.Join(",", duplicate)})";
    }
}
