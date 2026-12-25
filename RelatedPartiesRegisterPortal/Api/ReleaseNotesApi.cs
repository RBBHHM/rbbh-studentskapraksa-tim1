using RBI.ApiCore;
using Microsoft.Extensions.Logging;

namespace RBBH.RelatedPartiesRegister.Web.Api;

public sealed record ReleaseNoteEntry(string Tag, string Title, string Body,
    DateTimeOffset? PublishedAt, string Url, string Environment);
public sealed record ReleaseNoteEntries(IReadOnlyList<ReleaseNoteEntry> Items);

public sealed record TrackedReleaseRow(long Id, string Version, string Head, int CommitCount,
    DateTimeOffset CreatedAt, DateTimeOffset? ModifiedAt, string? ModifiedBy, string Comment = "");
public sealed record TrackedReleasePage(IReadOnlyList<TrackedReleaseRow> Items, bool HasNext, int? TotalPages = null);
public sealed record TrackedCommit(string Sha, string Message);
public sealed record TrackedReleaseDetails(long Id, string? PreviousHead, string Head, string Comment,
    DateTimeOffset? ModifiedAt, IReadOnlyList<TrackedCommit> Commits);

public interface IReleaseNotesApi
{
    Task<TrackedReleasePage> TrackedAsync(string environment, int page, CancellationToken token = default);
    Task<TrackedReleaseDetails> DetailsAsync(long id, CancellationToken token = default);
    Task<TrackedReleaseDetails> FindAsync(string environment, string version, CancellationToken token = default);
    Task<TrackedReleaseDetails> SaveAsync(long id, string comment, DateTimeOffset? expectedModifiedAt, CancellationToken token = default);
    Task<ReleaseNoteEntries> ListAsync(string environment = "uat", CancellationToken token = default);
}

public sealed class ReleaseNotesApi(IRbiApiTransport transport, ILogger<ReleaseNotesApi> logger) : IReleaseNotesApi
{
    public async Task<ReleaseNoteEntries> ListAsync(string environment = "uat", CancellationToken token = default)
    {
        if (environment is not ("uat" or "prod")) throw new ArgumentOutOfRangeException(nameof(environment));
        var result = await transport.GetAsync<ReleaseNoteEntries>(
            $"api/release-notes?environment={environment}", token);
        token.ThrowIfCancellationRequested();
        if (!result.IsSuccess || result.Value.Items is null)
            throw new RegistryApiException(result.Error?.StatusCode);
        return result.Value;
    }

    public async Task<TrackedReleasePage> TrackedAsync(string environment, int page, CancellationToken token = default)
    {
        if (environment is not ("uat" or "prod")) throw new ArgumentOutOfRangeException(nameof(environment));
        return Value(await transport.GetAsync<TrackedReleasePage>($"api/release-notes/tracked?environment={environment}&page={page}", token), token);
    }

    public async Task<TrackedReleaseDetails> DetailsAsync(long id, CancellationToken token = default) =>
        Value(await transport.GetAsync<TrackedReleaseDetails>($"api/release-notes/tracked/{id:D}", token), token);

    public async Task<TrackedReleaseDetails> FindAsync(string environment, string version, CancellationToken token = default) =>
        Value(await transport.GetAsync<TrackedReleaseDetails>($"api/release-notes/tracked/{Uri.EscapeDataString(environment)}/{Uri.EscapeDataString(version)}", token), token);

    public async Task<TrackedReleaseDetails> SaveAsync(long id, string comment, DateTimeOffset? expectedModifiedAt,
        CancellationToken token = default)
    {
        var result = await transport.SendAsync<TrackedReleaseDetails>(HttpMethod.Put, $"api/release-notes/tracked/{id:D}",
            new { comment, expectedModifiedAt }, token);
        token.ThrowIfCancellationRequested();
        if (!result.IsSuccess || result.Value is null)
        {
            // Never log the comment, user identity, token, concrete URL or upstream response body.
            logger.LogWarning("Release comment save failed. Method PUT. Route api/release-notes/tracked/{ReleaseIdTemplate}. Status {StatusCode}. ErrorKind {ErrorKind}",
                "{id}", (int?)result.Error?.StatusCode, result.Error?.Kind);
        }
        var saved = Value(result, token);
        if (saved.Id != id || saved.ModifiedAt is null || saved.Comment != comment.Trim())
        {
            logger.LogWarning("Release comment save returned an unexpected response contract. Method PUT.");
            throw new RegistryApiException(System.Net.HttpStatusCode.OK);
        }
        return saved;
    }

    private static T Value<T>(RbiApiResult<T> result, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!result.IsSuccess || result.Value is null)
            throw new RegistryApiException(result.Error?.StatusCode, result.Error?.Code);
        return result.Value;
    }

}

internal sealed class UnconfiguredReleaseNotesApi : IReleaseNotesApi
{
    public Task<ReleaseNoteEntries> ListAsync(string environment = "uat", CancellationToken token = default) =>
        Task.FromException<ReleaseNoteEntries>(new RegistryApiException());
    public Task<TrackedReleasePage> TrackedAsync(string environment, int page, CancellationToken token = default) =>
        Task.FromException<TrackedReleasePage>(new RegistryApiException());
    public Task<TrackedReleaseDetails> DetailsAsync(long id, CancellationToken token = default) =>
        Task.FromException<TrackedReleaseDetails>(new RegistryApiException());
    public Task<TrackedReleaseDetails> FindAsync(string environment, string version, CancellationToken token = default) =>
        Task.FromException<TrackedReleaseDetails>(new RegistryApiException());
    public Task<TrackedReleaseDetails> SaveAsync(long id, string comment, DateTimeOffset? expectedModifiedAt,
        CancellationToken token = default) => Task.FromException<TrackedReleaseDetails>(new RegistryApiException());

}
