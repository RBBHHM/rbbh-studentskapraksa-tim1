using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.DL.Entities.Notifications;
using RBBH.ConnectedParties.Helpers;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.API.Controllers;

[ApiController, Route("api/notifications"), Authorize(Policy = ApplicationPolicies.ApplicationAccess)]
public sealed class NotificationsController(ConnectedPartiesDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<object> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20,
        [FromQuery] bool unreadOnly = false, CancellationToken ct = default)
    {
        page = Math.Max(1, page); pageSize = Math.Clamp(pageSize, 1, 200);
        var query = Inbox().AsNoTracking();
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
        var unreadCount = await Inbox().CountAsync(row => row.ReadAt == null, ct);
        return new { unreadCount };
    }

    [HttpPost("{id:long}/read")]
    public async Task<IActionResult> MarkRead(long id, CancellationToken ct)
    {
        var row = await Inbox().SingleOrDefaultAsync(row => row.Id == id, ct);
        if (row is null) return NotFound();
        row.ReadAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync(ct);
        return NoContent();
    }
    private IQueryable<ApplicationNotification> Inbox()
    {
        var subject = AuthenticatedActor.RequireSubject(User);
        var userId = AuthenticatedActor.ApplicationUserId(User);
        return db.Notifications.Where(row =>
            (row.RecipientApplicationUserId == null && row.RecipientSubject == subject) ||
            (userId.HasValue && row.RecipientApplicationUserId == userId));
    }
}
