using System.Text.RegularExpressions;
using RBI.ApiCore;

namespace RBBH.RelatedPartiesRegister.Web.Api;

public enum ReportKind { Daily, Monthly }
public sealed record ReportEntry(long Id, string ReportType, DateTime ReportDate, int TotalClients,
    int ClientsWithBreachedLimit, decimal TotalExposure, string CreatedBy, DateTime CreatedAt, string? DataSource = null, bool IsAuthoritative = false)
{
    public int? RegistryClients { get; init; }
}
public sealed record ReportArchive(IReadOnlyList<ReportEntry> Items, int Total, int Page, int PageSize);
public sealed record FbaReportPeriods(bool Configured, IReadOnlyList<string> Periods);
public interface IReportsApi
{
    Task<ReportArchive> ListAsync(ReportKind kind, int page = 1, CancellationToken token = default);
    Task<ReportEntry> GenerateDailyAsync(CancellationToken token = default);
    Task<ReportEntry> GenerateMonthlyAsync(int year, int month, CancellationToken token = default);
    Task<ReportArchive> ListRegulatoryAsync(ReportKind kind, int page, CancellationToken token) => ListAsync(kind, page, token);
    Task<ReportEntry> GenerateRegulatoryDailyAsync(CancellationToken token) => GenerateDailyAsync(token);
    Task<ReportEntry> GenerateRegulatoryMonthlyAsync(int year, int month, CancellationToken token) => GenerateMonthlyAsync(year, month, token);
    Task<FbaReportPeriods> ListFbaPeriodsAsync(CancellationToken token = default) =>
        Task.FromException<FbaReportPeriods>(new RegistryApiException());
    Task<ReportEntry> GenerateFbaMonthlyAsync(int year, int month, CancellationToken token = default) =>
        Task.FromException<ReportEntry>(new RegistryApiException());
    Task<RbiApiFile> DownloadAsync(long id, CancellationToken token = default);
    Task<RbiApiFile> ExportAllAsync(CancellationToken token = default);
    Task<RbiApiFile> ExportClientAsync(string identifier, CancellationToken token = default);
}
// A dedicated client gives both regulatory monthly and FBA generation a longer
// request deadline. All other report operations keep the original Reports client.
public interface IInternalMonthlyReportApi
{
    Task<RbiApiResult<ReportEntry>> GenerateAsync(string path, CancellationToken token);
}
public sealed class InternalMonthlyReportApi(IRbiApiFileTransport transport) : IInternalMonthlyReportApi
{
    public Task<RbiApiResult<ReportEntry>> GenerateAsync(string path, CancellationToken token) =>
        transport.SendAsync<ReportEntry>(HttpMethod.Post, path, cancellationToken: token);
}
public sealed class ReportsApi(IRbiApiFileTransport transport, IInternalMonthlyReportApi? internalMonthly = null) : IReportsApi
{
    public Task<ReportArchive> ListAsync(ReportKind kind, int page = 1, CancellationToken token = default) =>
        ListReportsAsync(kind, page, token, regulatory: false);

    public Task<ReportArchive> ListRegulatoryAsync(ReportKind kind, int page, CancellationToken token) =>
        ListReportsAsync(kind, page, token, regulatory: true);

    private async Task<ReportArchive> ListReportsAsync(ReportKind kind, int page, CancellationToken token, bool regulatory)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(page, 1);
        var path = kind switch { ReportKind.Daily => "daily", ReportKind.Monthly => "monthly", _ => throw new ArgumentOutOfRangeException(nameof(kind)) };
        var query = $"page={page}&pageSize=100";
        if (regulatory) query += "&regulatory=true";
        return Value(await transport.GetAsync<ReportArchive>($"api/reports/{path}?{query}", token), token);
    }
    public async Task<FbaReportPeriods> ListFbaPeriodsAsync(CancellationToken token = default) =>
        Value(await transport.GetAsync<FbaReportPeriods>("api/reports/monthly/fba-periods", token), token);

    public async Task<ReportEntry> GenerateDailyAsync(CancellationToken token = default) =>
        Value(await transport.SendAsync<ReportEntry>(HttpMethod.Post, "api/reports/daily", cancellationToken: token), token);
    public async Task<ReportEntry> GenerateRegulatoryDailyAsync(CancellationToken token) =>
        Value(await transport.SendAsync<ReportEntry>(HttpMethod.Post, "api/reports/daily?regulatory=true", cancellationToken: token), token);

    public Task<ReportEntry> GenerateRegulatoryMonthlyAsync(int year, int month, CancellationToken token) =>
        GenerateMonthlyReportAsync(year, month, false, token, regulatory: true);

    public Task<ReportEntry> GenerateMonthlyAsync(int year, int month, CancellationToken token = default) =>
        GenerateMonthlyReportAsync(year, month, false, token);
    public Task<ReportEntry> GenerateFbaMonthlyAsync(int year, int month, CancellationToken token = default) =>
        GenerateMonthlyReportAsync(year, month, true, token);
    private async Task<ReportEntry> GenerateMonthlyReportAsync(int year, int month, bool fba, CancellationToken token, bool regulatory = false)
    {
        if (year < 2000 || year > DateTime.UtcNow.Year) throw new ArgumentOutOfRangeException(nameof(year));
        if (month is < 1 or > 12) throw new ArgumentOutOfRangeException(nameof(month));
        var path = $"api/reports/monthly/{year}/{month}";
        if (fba) path += "?format=fba";
        else if (regulatory) path += "?regulatory=true";
        if ((regulatory || fba) && internalMonthly is not null)
            return Value(await internalMonthly.GenerateAsync(path, token), token);
        return Value(await transport.SendAsync<ReportEntry>(HttpMethod.Post, path, cancellationToken: token), token);
    }
    public async Task<RbiApiFile> DownloadAsync(long id, CancellationToken token = default) =>
        Value(await transport.DownloadAsync($"api/reports/export/generated/{id:D}", cancellationToken: token), token);
    public async Task<RbiApiFile> ExportAllAsync(CancellationToken token = default) =>
        Value(await transport.DownloadAsync("api/reports/export/all-clients", cancellationToken: token), token);
    public async Task<RbiApiFile> ExportClientAsync(string identifier, CancellationToken token = default)
    {
        if (!ValidIdentifier(identifier)) throw new ArgumentException("Use the existing numeric tax/FBA identifier contract.", nameof(identifier));
        return Value(await transport.DownloadAsync("api/reports/export/client/" + Uri.EscapeDataString(identifier.Trim()), cancellationToken: token), token);
    }
    public static bool ValidIdentifier(string? value) => Regex.IsMatch(value?.Trim() ?? "", "^[0-9]{1,13}$");
    private static T Value<T>(RbiApiResult<T> result, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!result.IsSuccess)
        {
            var error = result.Error;
            throw new RegistryApiException(error?.StatusCode, error?.Code)
            {
                TraceId = error?.TraceId,
                TimedOut = error?.Kind == RbiApiErrorKind.Timeout
            };
        }
        return result.Value;
    }
}
internal sealed class UnconfiguredReportsApi : IReportsApi
{
    private static Task<T> Unavailable<T>() => Task.FromException<T>(new RegistryApiException());
    public Task<ReportArchive> ListAsync(ReportKind kind, int page = 1, CancellationToken token = default) => Unavailable<ReportArchive>();
    public Task<ReportEntry> GenerateDailyAsync(CancellationToken token = default) => Unavailable<ReportEntry>();
    public Task<ReportEntry> GenerateMonthlyAsync(int year, int month, CancellationToken token = default) => Unavailable<ReportEntry>();
    public Task<RbiApiFile> DownloadAsync(long id, CancellationToken token = default) => Unavailable<RbiApiFile>();
    public Task<RbiApiFile> ExportAllAsync(CancellationToken token = default) => Unavailable<RbiApiFile>();
    public Task<RbiApiFile> ExportClientAsync(string identifier, CancellationToken token = default) => Unavailable<RbiApiFile>();
}
