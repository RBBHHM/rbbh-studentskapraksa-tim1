using System.Security.Claims;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.Entities.Users;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.IoC.Extensions.Authentication;

public sealed record ApplicationIdentity(AppUser? User, bool Denied);

public sealed class ApplicationIdentityResolver(ConnectedPartiesDbContext db)
{
    public async Task<ApplicationIdentity> ResolveAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true) return new(null, true);
        var subject = RBBH.ConnectedParties.Helpers.AuthenticatedActor.Subject(principal);
        if (subject is not null && (string.IsNullOrWhiteSpace(subject) || subject.Length > 100 || subject != subject.Trim())) return new(null, true);
        if (!string.IsNullOrEmpty(subject))
        {
            var confirmed = await db.AppUsers.IgnoreQueryFilters().SingleOrDefaultAsync(user =>
                user.KeycloakSubjectConfirmed && user.KeycloakId == subject);
            if (confirmed is not null) return string.Equals(confirmed.KeycloakId, subject, StringComparison.Ordinal)
                ? new(confirmed, !confirmed.IsActive) : new(null, true);
            // A historical disabled identifier is a deny marker, never proof of a role grant.
            if (await db.AppUsers.IgnoreQueryFilters().AnyAsync(user => !user.IsActive && user.KeycloakId == subject))
                return new(null, true);
        }

        // The bank's central AD/HIID username is unique, managed by IAM and not
        // user-editable. Email is contact data, not a key for application access.
        var username = RBBH.ConnectedParties.Helpers.AuthenticatedActor.DirectoryUsername(principal);
        if (username is null) return new(null, false);
        var normalized = username.ToUpperInvariant();
        var matches = await db.AppUsers.IgnoreQueryFilters()
            .Where(user => user.Username.Trim().ToUpper() == normalized).Take(2).ToListAsync();
        if (matches.Count == 0) return new(null, false);
        if (matches.Any(user => !user.IsActive)) return new(null, true);
        if (matches.Count != 1 || matches[0].KeycloakSubjectConfirmed || string.IsNullOrEmpty(subject))
            return new(null, false); // Never take over a different established subject.

        var candidateId = matches[0].Id;
        return await UsersMutationBoundary.ExecuteAsync(db, async () =>
        {
            var row = await db.AppUsers.IgnoreQueryFilters().SingleAsync(user => user.Id == candidateId);
            if (!row.IsActive) return new ApplicationIdentity(null, true);
            if (row.KeycloakSubjectConfirmed)
                return row.KeycloakId == subject ? new ApplicationIdentity(row, false) : new ApplicationIdentity(null, false);
            // Recheck the directory username inside the mutation boundary as well.
            var currentMatches = await db.AppUsers.IgnoreQueryFilters()
                .Where(user => user.Username.Trim().ToUpper() == normalized).Take(2).ToListAsync();
            if (currentMatches.Any(user => !user.IsActive)) return new ApplicationIdentity(null, true);
            if (currentMatches.Count != 1 || currentMatches[0].Id != candidateId)
                return new ApplicationIdentity(null, false);
            var duplicateSubject = await db.AppUsers.IgnoreQueryFilters().AnyAsync(user => user.Id != row.Id && user.KeycloakId == subject);
            if (duplicateSubject) return new ApplicationIdentity(null, true);
            var previousIdentifier = row.KeycloakId;
            row.KeycloakId = subject;
            row.KeycloakSubjectConfirmed = true;
            row.ModifiedAt = DateTime.UtcNow;
            row.ModifiedBy = row.Username;
            await db.SaveChangesAsync();
            await new AuditService(db).LogAsync(new()
            {
                TableName = "AppUser",
                Action = "SUBJECT_LINK",
                Username = row.ModifiedBy,
                OldValues = System.Text.Json.JsonSerializer.Serialize(new { legacyIdentifier = previousIdentifier }),
                NewValues = System.Text.Json.JsonSerializer.Serialize(new { confirmedSubject = subject })
            });
            return new ApplicationIdentity(row, false);
        }, () => new ApplicationIdentity(null, true), CancellationToken.None);
    }
}
