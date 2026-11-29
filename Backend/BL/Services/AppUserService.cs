using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.Users;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.DL.Entities.Users;
using RBBH.ConnectedParties.Exceptions.Validations;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.BL.Services;

public partial class AppUserService(ConnectedPartiesDbContext dbContext, KeycloakAdminService keycloakAdmin, IAuditService audit, IHttpContextAccessor? accessor = null) : IAppUserService
{
    private readonly ConnectedPartiesDbContext _db = dbContext;
    private readonly KeycloakAdminService _keycloakAdmin = keycloakAdmin;
    private readonly IAuditService _audit = audit;

    public async Task<Result<GetUsersResponseDTO>> GetUsersAsync(
        int page, int pageSize, string? search, string? role)
    {
        var ct = accessor?.HttpContext?.RequestAborted ?? CancellationToken.None;
        page = Math.Max(page, 1);
        pageSize = Math.Clamp(pageSize, 1, 200);
        var query = _db.AppUsers.AsNoTracking().AsQueryable();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToUpperInvariant();
            query = query.Where(user => user.Username.ToUpper().Contains(term)
                || user.Email.ToUpper().Contains(term)
                || (user.FirstName + " " + user.LastName).ToUpper().Contains(term));
        }

        if (!string.IsNullOrWhiteSpace(role))
        {
            var normalizedRole = role.Trim().ToUpperInvariant();
            var activeAssignments = _db.UserRoles.Where(assignment => assignment.IsActive && assignment.Role.IsActive);
            query = normalizedRole == ApplicationAccessRoles.Guest.ToUpperInvariant()
                ? query.Where(user => user.IsActive && !activeAssignments.Any(assignment =>
                    assignment.UserId == user.Id && assignment.Role.Name != ApplicationAccessRoles.Guest))
                : query.Where(user => activeAssignments.Any(assignment => assignment.UserId == user.Id &&
                    assignment.Role.Name.ToUpper() == normalizedRole));
        }
        var users = await query.OrderBy(user => user.LastName).ThenBy(user => user.FirstName).ThenBy(user => user.Id)
            .Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue)).Take(pageSize)
            .Select(user => new { user.Id, user.Username, user.FirstName, user.LastName, user.Email, user.IsActive, user.KeycloakSubjectConfirmed })
            .ToListAsync(ct);
        var total = page == 1 && users.Count < pageSize ? users.Count : await query.CountAsync(ct);
        var userIds = users.Select(user => user.Id).ToArray();
        var assignments = userIds.Length == 0 ? null : await _db.UserRoles.AsNoTracking()
            .Where(assignment => userIds.Contains(assignment.UserId) && assignment.IsActive &&
                assignment.Role.IsActive && assignment.Role.Name != ApplicationAccessRoles.Guest)
            .Select(assignment => new { assignment.UserId, assignment.RoleId, assignment.Role.Name })
            .ToListAsync(ct);
        var rolesByUser = (assignments ?? []).ToLookup(assignment => assignment.UserId);
        var eligibleUsers = users.Where(user => user.IsActive && user.KeycloakSubjectConfirmed).Select(user => user.Id).ToHashSet();
        var roleIds = (assignments ?? []).Where(assignment => eligibleUsers.Contains(assignment.UserId))
            .Select(assignment => assignment.RoleId).Distinct().ToArray();
        var grants = roleIds.Length == 0 ? null : await _db.RolePermissions.AsNoTracking()
            .Where(mapping => roleIds.Contains(mapping.RoleId) && mapping.Role.IsActive && mapping.Permission.IsActive)
            .Select(mapping => new { mapping.RoleId, mapping.Permission.Code }).ToListAsync(ct);
        var grantsByRole = (grants ?? []).ToLookup(grant => grant.RoleId, grant => grant.Code);
        var guestPermissions = RolePermissionMatrix.PermissionsByRole[ApplicationAccessRoles.Guest];

        var result = users.Select(user =>
        {
            var roles = rolesByUser[user.Id];
            IEnumerable<string> permissions = user.KeycloakSubjectConfirmed
                ? roles.SelectMany(role => grantsByRole[role.RoleId])
                : [];
            return new UserDTO
            {
                Id = user.Id,
                Username = user.Username,
                FirstName = user.FirstName,
                LastName = user.LastName,
                Email = user.Email,
                IsActive = user.IsActive,
                IdentityConfirmed = user.KeycloakSubjectConfirmed,
                Roles = roles.Select(role => role.Name).ToList(),
                EffectivePermissions = user.IsActive
                    ? permissions.Concat(guestPermissions).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList()
                    : []
            };
        }).ToList();
        return Result<GetUsersResponseDTO>.Success(new GetUsersResponseDTO
        {
            Users = result,
            Total = total,
            Page = page,
            PageSize = pageSize
        });
    }

    public async Task<Result<UserDTO>> CreateUserAsync(CreateUserDTO dto, string createdBy)
    {
        var requestedRoleIds = dto.RoleIds
            .Concat(long.TryParse(dto.RoleId, out var legacyRoleId) ? [legacyRoleId] : [])
            .Where(id => id != 0)
            .Distinct()
            .ToArray();
        var ct = accessor?.HttpContext?.RequestAborted ?? CancellationToken.None;
        var actor = accessor?.HttpContext?.User is { Identity.IsAuthenticated: true } principal
            ? Helpers.AuthenticatedActor.Capture(principal) : new Helpers.ActorIdentity(null, createdBy, null);
        createdBy = actor.DisplayName;
        var normalizedEmail = dto.Email.Trim().ToLowerInvariant();
        if (!System.Net.Mail.MailAddress.TryCreate(normalizedEmail, out var email) || email.Address != normalizedEmail || normalizedEmail.Length > 200)
            return Result<UserDTO>.ValidationError(BackendMessages.Message("validation.users.email.invalid"), code: "users.email_invalid");
        var requestedUsername = dto.Username.Trim().ToUpperInvariant();
        var normalizedAddress = normalizedEmail.ToUpperInvariant();
        var duplicateMessage = BackendMessages.Message("validation.users.identity.duplicate");
        if (await _db.AppUsers.IgnoreQueryFilters().AnyAsync(user =>
            user.Username.Trim().ToUpper() == requestedUsername || user.Email.Trim().ToUpper() == normalizedAddress, ct))
            return Result<UserDTO>.ValidationError(duplicateMessage, code: "users.duplicate");

        KeycloakIdentity? identity = null;
        if (_keycloakAdmin.IsEnabled)
        {
            var lookup = await _keycloakAdmin.FindByEmailAsync(normalizedEmail, ct);
            if (lookup.Status == KeycloakLookupStatus.Missing)
                return Result<UserDTO>.ValidationError(BackendMessages.Message("validation.users.identity.missing"), code: "users.identity_missing");
            if (lookup.Status == KeycloakLookupStatus.Ambiguous)
                return Result<UserDTO>.ValidationError(BackendMessages.Message("errors.identity.ambiguous"), code: "identity.ambiguous");
            // An unavailable lookup leaves the local profile pending, without effective grants.
            identity = lookup.Identity;
        }
        var keycloakId = identity?.Subject ?? Guid.NewGuid().ToString();
        dto.Username = identity?.Username ?? dto.Username;
        dto.FirstName = identity?.FirstName ?? dto.FirstName;
        dto.LastName = identity?.LastName ?? dto.LastName;
        return await UsersMutationBoundary.ExecuteAsync(_db, async () =>
        {
        var username = dto.Username.Trim(); var normalizedName = username.ToUpperInvariant();
        if (string.IsNullOrEmpty(username) || username.Length > 100 || string.IsNullOrWhiteSpace(dto.FirstName) || dto.FirstName.Length > 100 || string.IsNullOrWhiteSpace(dto.LastName) || dto.LastName.Length > 100)
            return Result<UserDTO>.ValidationError(BackendMessages.Message("validation.users.names.invalid"), code: "users.names_invalid");
        if (await _db.AppUsers.IgnoreQueryFilters().AnyAsync(user => user.Username.Trim().ToUpper() == normalizedName || user.Username.Trim().ToUpper() == requestedUsername || user.Email.Trim().ToUpper() == normalizedAddress || user.KeycloakId == keycloakId, ct))
            return Result<UserDTO>.ValidationError(duplicateMessage, code: "users.duplicate");
        var localRoles = await _db.Roles.Where(role => requestedRoleIds.Contains(role.Id) && role.IsActive).ToListAsync(ct);
        if (localRoles.Count != requestedRoleIds.Length || localRoles.Any(role => role.Name == ApplicationAccessRoles.Guest))
            return Result<UserDTO>.ValidationError(BackendMessages.Message("validation.users.roles.invalid"), code: "users.roles_invalid");
        var roleNames = localRoles.Select(role => role.Name).ToList();
        var user = new AppUser
        {
            KeycloakId = keycloakId, // Unconfirmed placeholder when provider administration is disabled.
            KeycloakSubjectConfirmed = identity is not null,
            Username = dto.Username.Trim(),
            FirstName = dto.FirstName.Trim(),
            LastName = dto.LastName.Trim(),
            Email = normalizedEmail,
            IsActive = dto.IsActive,
            CreatedBy = createdBy,
            CreatedAt = DateTime.UtcNow
        };

        _db.AppUsers.Add(user);

        foreach (var role in localRoles)
        {
            _db.UserRoles.Add(new DL.Entities.Role.UserRole
            {
                UserId = user.Id,
                RoleId = role.Id,
                IsActive = true,
                CreatedAt = DateTime.UtcNow,
                CreatedBy = createdBy
            });
        }

        UserAccountNotices.Welcome(_db, user);
        UserAccountNotices.RolesChanged(_db, user, [], roleNames);
        await _db.SaveChangesAsync(ct);

        // Audit log — CREATE
        await _audit.LogAsync(new AuditEntry
        {
            TableName = "AppUser",
            Action = "CREATE",
            NewValues = System.Text.Json.JsonSerializer.Serialize(new
            { user.Username, user.Email, user.IsActive, Roles = roleNames }),
            UserId = actor.Subject ?? createdBy,
            Username = createdBy,

        });

        return Result<UserDTO>.Success(new UserDTO
        {
            Id = user.Id,
            Username = user.Username,
            FirstName = user.FirstName,
            LastName = user.LastName,
            Email = user.Email,
            IsActive = user.IsActive,
            IdentityConfirmed = user.KeycloakSubjectConfirmed,
            Roles = roleNames,
            EffectivePermissions = user.IsActive ? (await _db.RolePermissions
                .Where(mapping => user.KeycloakSubjectConfirmed && mapping.Role.IsActive && mapping.Permission.IsActive && roleNames.Contains(mapping.Role.Name))
                .Select(mapping => mapping.Permission.Code).ToListAsync())
                .Concat(RolePermissionMatrix.PermissionsByRole[ApplicationAccessRoles.Guest]).Distinct(StringComparer.Ordinal).ToList() : []
        });
        }, () => Result<UserDTO>.ValidationError(BackendMessages.Message("errors.request.busy")), ct);
    }
}
