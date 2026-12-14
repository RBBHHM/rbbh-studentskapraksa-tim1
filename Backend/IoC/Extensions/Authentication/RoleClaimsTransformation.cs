using Microsoft.AspNetCore.Authentication;
using Microsoft.EntityFrameworkCore;
using System.Security.Claims;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.IoC.Extensions.Authentication
{
    public class RoleClaimsTransformation(ConnectedPartiesDbContext db, IConfiguration? configuration = null) : IClaimsTransformation
    {
        private const string ApplicationIdentityLabel = "RBBH.ApplicationAuthorization";

        public async Task<ClaimsPrincipal> TransformAsync(ClaimsPrincipal principal)
        {
            if (principal.Identity?.IsAuthenticated != true)
                return principal;

            // Identity-provider claims authenticate the user, never grant application
            // permissions. Recompute from the DB, including repeated transforms, so
            // an incoming/serialized marker cannot bypass lookup or retain old grants.
            var identity = principal.Identities.FirstOrDefault(item => item.Label == ApplicationIdentityLabel);
            var addIdentity = identity is null;
            foreach (var source in principal.Identities)
            {
                foreach (var claim in source.Claims.Where(claim =>
                             claim.Type == "permission" || claim.Type == "rct_done" ||
                             claim.Type == RBBH.ConnectedParties.Helpers.AuthenticatedActor.ApplicationUserIdClaim ||
                             claim.Type == RBBH.ConnectedParties.Helpers.AuthenticatedActor.ApplicationUsernameClaim ||
                             claim.Type == source.RoleClaimType || claim.Type == ClaimTypes.Role ||
                             claim.Type == "role" || claim.Type == "roles").ToArray())
                    source.RemoveClaim(claim);
            }
            identity ??= new ClaimsIdentity { Label = ApplicationIdentityLabel };

            var resolution = await new ApplicationIdentityResolver(db, configuration).ResolveAsync(principal);
            var user = resolution.User;
            if (resolution.Denied)
            {
                if (addIdentity)
                    principal.AddIdentity(identity);
                return principal;
            }

            identity.AddClaim(new Claim(ClaimTypes.Role, ApplicationAccessRoles.Guest));
            if (user is not null)
            {
                identity.AddClaim(new Claim(RBBH.ConnectedParties.Helpers.AuthenticatedActor.ApplicationUserIdClaim, user.Id.ToString()));
                identity.AddClaim(new Claim(RBBH.ConnectedParties.Helpers.AuthenticatedActor.ApplicationUsernameClaim, user.Username));
            }
            var grants = user is null ? [] : await (
                from assignment in db.UserRoles.AsNoTracking()
                where assignment.IsActive && assignment.UserId == user.Id && assignment.Role.IsActive &&
                    assignment.Role.Name != ApplicationAccessRoles.Guest
                from mapping in assignment.Role.RolePermissions.Where(row => row.Permission.IsActive).DefaultIfEmpty()
                select new { Role = assignment.Role.Name, Permission = mapping == null ? null : mapping.Permission.Code })
                .Distinct().ToListAsync();
            foreach (var role in grants.Select(grant => grant.Role).Distinct(StringComparer.Ordinal))
                identity.AddClaim(new Claim(ClaimTypes.Role, role));

            var permissions = grants.Select(grant => grant.Permission).OfType<string>()
                .Concat(RolePermissionMatrix.PermissionsByRole[ApplicationAccessRoles.Guest]);
            foreach (var permission in permissions.Distinct(StringComparer.Ordinal))
                identity.AddClaim(new Claim("permission", permission));

            if (addIdentity)
                principal.AddIdentity(identity);
            return principal;
        }

    }
}
