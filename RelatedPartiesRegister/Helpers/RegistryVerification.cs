using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.Helpers;

internal static class RegistryVerification
{
    internal const string SelfDenied = "verification.self_denied";
    internal const string ProvenanceRequired = "verification.provenance_required";
    internal const string SharedRoleRequired = "verification.shared_role_required";

    internal static bool IsOwnRecord(string? createdBy, string username, IHttpContextAccessor? accessor)
    {
        if (string.IsNullOrWhiteSpace(createdBy)) return false;
        var principal = accessor?.HttpContext?.User;
        var email = principal?.FindFirst(ClaimTypes.Email)?.Value ?? principal?.FindFirst("email")?.Value;
        return string.Equals(createdBy.Trim(), username.Trim(), StringComparison.OrdinalIgnoreCase) ||
               string.Equals(createdBy.Trim(), email?.Trim(), StringComparison.OrdinalIgnoreCase);
    }
    internal static async Task RequireSharedRoleAsync(ConnectedPartiesDbContext db, string? createdBy,
        IHttpContextAccessor? accessor, string requiredRole, string writePermission)
    {
        var context = accessor?.HttpContext;
        var principal = context?.User;
        if (principal?.Identity?.IsAuthenticated != true)
            throw new BusinessRuleException(403, SharedRoleRequired);
        if (string.IsNullOrWhiteSpace(createdBy))
            throw new BusinessRuleException(409, ProvenanceRequired);

        var ct = context!.RequestAborted;
        var reviewerId = AuthenticatedActor.ApplicationUserId(principal);
        var subject = AuthenticatedActor.Subject(principal);
        var origin = createdBy.Trim();
        var normalized = origin.ToUpperInvariant();
        // New records carry the application username. Keep older aliases in the
        // same lookup so a value shared by two accounts cannot identify an author.
        var candidates = await db.AppUsers.AsNoTracking()
            .Where(user => user.Username.Trim().ToUpper() == normalized || user.Email.Trim().ToUpper() == normalized ||
                (user.KeycloakSubjectConfirmed && user.KeycloakId == origin))
            .Select(user => new { user.Id, user.IsActive }).Take(2).ToListAsync(ct);
        if (candidates.Count == 0)
        {
            // Older registry rows recorded the display name. Include inactive accounts
            // when checking for name collisions before attributing a historical record.
            var names = db.AppUsers.AsNoTracking()
                .Where(user => user.FirstName.Trim() != "" && user.LastName.Trim() != "")
                .Select(user => new
                {
                    user.Id,
                    IsActive = user.IsActive && user.KeycloakSubjectConfirmed,
                    Name = user.FirstName.Trim() + " " + user.LastName.Trim()
                });

            if (db.Database.IsSqlServer())
            {
                candidates = await names
                    .Where(user => EF.Functions.Collate(user.Name, "Latin1_General_100_CI_AI") == origin)
                    .Select(user => new { user.Id, user.IsActive }).Take(2).ToListAsync(ct);
            }
            else
            {
                var legacyName = FoldDisplayName(origin);
                candidates = (await names.ToListAsync(ct))
                    .Where(user => FoldDisplayName(user.Name) == legacyName)
                    .Select(user => new { user.Id, user.IsActive }).Take(2).ToList();
            }
        }
        if (candidates.Count != 1 || !candidates[0].IsActive)
            throw new BusinessRuleException(409, ProvenanceRequired);

        if (reviewerId is null && subject is not null)
            reviewerId = await db.AppUsers.AsNoTracking()
                .Where(user => user.IsActive && user.KeycloakSubjectConfirmed && user.KeycloakId == subject)
                .Select(user => (long?)user.Id).SingleOrDefaultAsync(ct);

        if (reviewerId == candidates[0].Id)
            throw new BusinessRuleException(400, SelfDenied);

        // Both accounts need the role for this register. Reviewer's edit rights may come from another role.
        var activeGrants = db.UserRoles.AsNoTracking().Where(grant =>
            grant.IsActive && grant.Role.IsActive && grant.Role.Name != ApplicationAccessRoles.Guest);
        var authorId = candidates[0].Id;
        var reviewerGrants = activeGrants.Where(grant => grant.UserId == reviewerId);
        var eligible = reviewerId is not null && await reviewerGrants.AnyAsync(grant =>
            grant.Role.Name == requiredRole &&
            activeGrants.Any(owner => owner.UserId == authorId && owner.RoleId == grant.RoleId) &&
            reviewerGrants.Any(editor => editor.Role.RolePermissions.Any(mapping =>
                mapping.Permission.IsActive && mapping.Permission.Code == writePermission)), ct);
        if (!eligible)
            throw new BusinessRuleException(403, SharedRoleRequired);
    }
    private static string FoldDisplayName(string name) =>
        string.Concat(name.Normalize(NormalizationForm.FormD)
            .Where(character => CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark))
            .ToUpperInvariant();
}
