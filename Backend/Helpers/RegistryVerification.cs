using System.Security.Claims;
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
        IHttpContextAccessor? accessor, string writePermission)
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
        var candidates = await db.AppUsers.AsNoTracking()
            .Where(user => user.Username.Trim().ToUpper() == normalized || user.Email.Trim().ToUpper() == normalized ||
                (user.KeycloakSubjectConfirmed && user.KeycloakId == origin))
            .Select(user => new { user.Id, user.IsActive }).Take(2).ToListAsync(ct);
        if (candidates.Count == 0)
        {
            // Older registry rows recorded the display name. Include inactive accounts
            // when checking for name collisions before attributing a historical record.
            candidates = await db.AppUsers.AsNoTracking()
                .Where(user => user.FirstName.Trim() != "" && user.LastName.Trim() != "" &&
                    (user.FirstName.Trim() + " " + user.LastName.Trim()).ToUpper() == normalized)
                .Select(user => new { user.Id, IsActive = user.IsActive && user.KeycloakSubjectConfirmed })
                .Take(2).ToListAsync(ct);
        }
        if (candidates.Count != 1 || !candidates[0].IsActive)
            throw new BusinessRuleException(409, ProvenanceRequired);

        if (reviewerId is null && subject is not null)
            reviewerId = await db.AppUsers.AsNoTracking()
                .Where(user => user.IsActive && user.KeycloakSubjectConfirmed && user.KeycloakId == subject)
                .Select(user => (long?)user.Id).SingleOrDefaultAsync(ct);

        if (reviewerId == candidates[0].Id)
            throw new BusinessRuleException(400, SelfDenied);

        var shared = reviewerId is not null && await db.UserRoles.AsNoTracking().AnyAsync(grant =>
            grant.UserId == reviewerId && grant.IsActive && grant.Role.IsActive &&
            grant.Role.Name != ApplicationAccessRoles.Guest &&
            grant.Role.RolePermissions.Any(role => role.Permission.IsActive && role.Permission.Code == writePermission) &&
            db.UserRoles.Any(owner => owner.UserId == candidates[0].Id && owner.IsActive && owner.RoleId == grant.RoleId), ct);
        if (!shared)
            throw new BusinessRuleException(403, SharedRoleRequired);
    }
}
