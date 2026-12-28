using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Entities.Notifications;
using RBBH.ConnectedParties.DL.Entities.Users;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.BL.Services;

public sealed partial class TrackedReleaseService(ConnectedPartiesDbContext db)
{
    internal const string TitleKey = "notifications.release.update.title";
    private static readonly SemaphoreSlim LocalInsertGate = new(1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static bool IsEnvironment(string value) => value is "uat" or "prod";

    internal static IQueryable<AppUser> Recipients(ConnectedPartiesDbContext context) =>
        context.AppUsers.AsNoTracking().Where(user => user.IsActive && user.KeycloakSubjectConfirmed && user.KeycloakId != "" &&
            context.UserRoles.Any(grant => grant.UserId == user.Id && grant.IsActive && grant.Role.IsActive &&
                grant.Role.Name == ApplicationAccessRoles.ItAdmin && grant.Role.RolePermissions.Any(mapping =>
                    mapping.Permission.IsActive && mapping.Permission.Code == ApplicationPermissions.ReleaseNotesManage)));

    public async Task<TrackedReleasePage> ListAsync(string environment, int page, CancellationToken ct)
    {
        const int pageSize = 20;
        var query = db.TrackedReleases.AsNoTracking().Where(row => row.Environment == environment);
        var total = await query.CountAsync(ct);
        var rows = await query.OrderByDescending(row => row.CreatedAt).ThenByDescending(row => row.Id)
            .Skip((page - 1) * pageSize).Take(pageSize + 1)
            .Select(row => new TrackedReleaseSummary(row.Id, row.Version, row.Head, row.CommitCount,
                row.CreatedAt, row.ModifiedAt, row.ModifiedBy,
                row.Comment.Length > 240 ? row.Comment.Substring(0, 240) : row.Comment)).ToListAsync(ct);
        return new(rows.Take(pageSize).ToArray(), rows.Count > pageSize, Math.Max(1, (int)Math.Ceiling(total / (double)pageSize)));
    }

    public async Task<TrackedReleaseDetails?> DetailsAsync(long id, CancellationToken ct)
    {
        var row = await db.TrackedReleases.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        return row is null ? null : Details(row);
    }

    public async Task<TrackedReleaseDetails?> FindAsync(string environment, string version, CancellationToken ct)
    {
        var row = await db.TrackedReleases.AsNoTracking()
            .SingleOrDefaultAsync(item => item.Environment == environment && item.Version == version, ct);
        return row is null ? null : Details(row);
    }

    public async Task<TrackedReleaseDetails?> UpdateAsync(long id, EditReleaseNotes input, string actor, CancellationToken ct)
    {
        var row = await db.TrackedReleases.AsTracking().SingleOrDefaultAsync(item => item.Id == id, ct);
        if (row is null) return null;
        if (row.ModifiedAt != input.ExpectedModifiedAt)
            throw new BusinessRuleException(409, "request.concurrent_change");
        row.Comment = input.Comment.Trim();
        row.ModifiedAt = DateTimeOffset.UtcNow;
        row.ModifiedBy = actor[..Math.Min(actor.Length, 200)];
        try { await db.SaveChangesAsync(ct); }
        catch (DbUpdateConcurrencyException) { throw new BusinessRuleException(409, "request.concurrent_change"); }
        return Details(row);
    }

    public async Task<bool> RegisterAsync(RegisterTrackedRelease input, CancellationToken ct)
    {
        if (!IsValid(input)) throw new BusinessRuleException(400, "release_notes.invalid_release");
        if (!db.Database.IsRelational()) await LocalInsertGate.WaitAsync(ct);
        try
        {
            if (await AlreadyRegisteredAsync(input, ct)) return false;

            db.TrackedReleases.Add(new TrackedRelease
            {
                Environment = input.Environment, Version = input.Version, Head = input.Head, PreviousHead = input.PreviousHead,
                CommitCount = input.Commits.Length, CommitsJson = JsonSerializer.Serialize(input.Commits, JsonOptions),
                CreatedAt = input.CreatedAt
            });
            var recipients = await Recipients(db).Select(user => new { user.KeycloakId, user.Email }).ToListAsync(ct);
            var parameters = JsonSerializer.Serialize(new { environment = input.Environment.ToUpperInvariant(), version = input.Version });
            foreach (var recipient in recipients)
            {
                var notice = new ApplicationNotification
                {
                    RecipientSubject = recipient.KeycloakId, RecipientEmail = recipient.Email,
                    EventKey = $"release:{input.Environment}:{input.Version}", TitleKey = TitleKey,
                    BodyKey = "notifications.release.update.body", ParametersJson = parameters,
                    Route = $"/app/release-notes?environment={input.Environment}&version={input.Version}"
                };
                if (MailAddress.TryCreate(recipient.Email, out var address) && address.Address == recipient.Email)
                    notice.Delivery = new NotificationDelivery { Notification = notice };
                db.Notifications.Add(notice);
            }

            try { await db.SaveChangesAsync(ct); }
            catch (DbUpdateException error) when (error.InnerException is SqlException { Number: 2601 or 2627 })
            {
                if (await AlreadyRegisteredAsync(input, ct)) return false;
                throw;
            }
            return true;
        }
        finally { if (!db.Database.IsRelational()) LocalInsertGate.Release(); }
    }

    private async Task<bool> AlreadyRegisteredAsync(RegisterTrackedRelease input, CancellationToken ct)
    {
        var head = await db.TrackedReleases.Where(row => row.Environment == input.Environment && row.Version == input.Version)
            .Select(row => row.Head).SingleOrDefaultAsync(ct);
        if (head is not null && head != input.Head)
            throw new BusinessRuleException(409, "release_notes.moved_tag");
        return head is not null;
    }

    private static TrackedReleaseDetails Details(TrackedRelease row) => new(row.Id, row.PreviousHead, row.Head,
        row.Comment, row.ModifiedAt, JsonSerializer.Deserialize<TrackedReleaseCommit[]>(row.CommitsJson, JsonOptions) ?? []);

    private static bool IsValid(RegisterTrackedRelease input) =>
        IsEnvironment(input.Environment) && input.Head is not null && CommitSha().IsMatch(input.Head) &&
        (input.PreviousHead is null || CommitSha().IsMatch(input.PreviousHead)) &&
        input.Version is { Length: <= 50 } && (input.Version == input.Head || (ImageVersionTag().IsMatch(input.Version) && input.Version.EndsWith("+" + input.Head[..12], StringComparison.Ordinal)) ||
            (input.Environment == "uat" && VersionTag().IsMatch(input.Version))) &&
        input.CreatedAt > DateTimeOffset.UnixEpoch && input.CreatedAt <= DateTimeOffset.UtcNow.AddMinutes(10) &&
        input.Commits is { Length: <= 50000 } &&
        input.Commits.All(commit => commit?.Sha is not null && CommitSha().IsMatch(commit.Sha) && commit.Message is not null) &&
        input.Commits.Select(commit => commit.Sha).Distinct(StringComparer.Ordinal).Count() == input.Commits.Length;

    [GeneratedRegex(@"\A[0-9a-f]{40}\z", RegexOptions.CultureInvariant)]
    private static partial Regex CommitSha();
    [GeneratedRegex(@"\Av[0-9]+\.[0-9]+\.[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex VersionTag();
    [GeneratedRegex(@"\Av[0-9]+\.[0-9]+\.[0-9]+\+[0-9a-f]{12}\z", RegexOptions.CultureInvariant)]
    private static partial Regex ImageVersionTag();
}

public sealed record RegisterTrackedRelease(string Environment, string Version, string Head, string? PreviousHead,
    DateTimeOffset CreatedAt, TrackedReleaseCommit[] Commits);
public sealed record TrackedReleaseCommit(string Sha, string Message);
public sealed record TrackedReleaseSummary(long Id, string Version, string Head, int CommitCount, DateTimeOffset CreatedAt,
    DateTimeOffset? ModifiedAt, string? ModifiedBy, string Comment = "");
public sealed record TrackedReleasePage(IReadOnlyList<TrackedReleaseSummary> Items, bool HasNext, int? TotalPages = null);
public sealed record TrackedReleaseDetails(long Id, string? PreviousHead, string Head, string Comment, DateTimeOffset? ModifiedAt,
    IReadOnlyList<TrackedReleaseCommit> Commits);
public sealed record EditReleaseNotes([System.ComponentModel.DataAnnotations.StringLength(12000)] string Comment,
    DateTimeOffset? ExpectedModifiedAt);
