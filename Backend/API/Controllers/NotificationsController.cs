using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Helpers;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

[ApiController, Route("api/notifications"), Authorize(Policy = ApplicationPolicies.ApplicationAccess)]
public sealed class NotificationsController(ConnectedPartiesDbContext db) : ControllerBase
{
    // Lifecycle notices belong to a local account, including before its provider subject is linked.
    // The prefix is reserved and never matches a provider subject by itself.
    private IQueryable<DL.Entities.Notifications.ApplicationNotification> OwnNotices()
    {
        var subject = AuthenticatedActor.RequireSubject(User);
        var localId = AuthenticatedActor.ApplicationUserId(User);
        var account = localId.HasValue ? "app-user:" + localId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        return db.Notifications.Where(row =>
            (!row.EventKey.StartsWith("user-lifecycle:") && row.RecipientSubject == subject) ||
            (localId.HasValue && row.EventKey.StartsWith("user-lifecycle:") && row.RecipientSubject == account &&
                row.TitleKey != "notifications.user.deleted.title"));
    }

    [HttpGet]
    public async Task<object> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] bool unreadOnly = false, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 200);
        var query = OwnNotices().AsNoTracking();
        var unreadCount = await query.CountAsync(row => row.ReadAt == null, ct);
        if (unreadOnly) query = query.Where(row => row.ReadAt == null);
        var total = unreadOnly ? unreadCount : await query.CountAsync(ct);
        var rows = await query.OrderByDescending(row => row.CreatedAt).ThenBy(row => row.Id)
            .Skip((int)Math.Min((long)(page - 1) * pageSize, int.MaxValue)).Take(pageSize).ToListAsync(ct);
        return new { items = rows.Select(row => new { row.Id, row.TitleKey, row.BodyKey,
            parameters = JsonSerializer.Deserialize<JsonElement>(row.ParametersJson), row.Route, row.CreatedAt, row.ReadAt }), total, page, pageSize, unreadCount };
    }

    [HttpGet("unread-count")]
    public async Task<object> UnreadCount(CancellationToken ct)
    {
        var unreadCount = await OwnNotices().CountAsync(row => row.ReadAt == null, ct);
        return new { unreadCount };
    }

    [HttpPost("{id:long}/read")]
    public async Task<IActionResult> MarkRead(long id, CancellationToken ct)
    {
        var row = await OwnNotices().SingleOrDefaultAsync(row => row.Id == id, ct);
        if (row is null) return NotFound();
        row.ReadAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
}
