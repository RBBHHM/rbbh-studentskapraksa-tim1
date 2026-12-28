using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.BL.Services;

/// <summary>Only sends committed notices; never replays business grants or decisions.</summary>
public sealed class NotificationDispatcher(ConnectedPartiesDbContext db, IEmailService mail,
    IConfiguration configuration, ILogger<NotificationDispatcher> logger, RuntimeLocalizationCatalog localization)
{
    private static readonly SemaphoreSlim LocalClaimGate = new(1, 1);

    public async Task<int> DeliverBatchAsync(CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var ids = await db.NotificationDeliveries.AsNoTracking().Where(row => row.DeliveredAt == null && row.Attempts < 5 &&
                row.NextAttemptAt <= now && (row.LeaseUntil == null || row.LeaseUntil < now))
            .OrderBy(row => row.NextAttemptAt).ThenBy(row => row.Id).Select(row => row.Id).Take(50).ToListAsync(ct);
        var delivered = 0;
        // One consistent persisted language pack per delivery batch; a missing or
        // unsuccessful lookup is not cached and remains retryable.
        RuntimeResourcePack? batchPack = null;
        foreach (var id in ids)
        {
            var lease = Guid.NewGuid();
            if (!await Claim(id, lease, ct)) continue;
            var row = await db.NotificationDeliveries.AsNoTracking().Include(row => row.Notification).SingleAsync(row => row.Id == id, ct);
            string? failure = null;
            var phase = "load-resources";
            try
            {
                var titleKey = row.Notification.TitleKey.Replace('_', '.');
                var bodyKey = row.Notification.BodyKey.Replace('_', '.');
                var pack = batchPack ?? await localization.ForRequest(null, ct);
                var title = localization.Text(titleKey, pack);
                var text = localization.Text(bodyKey, pack);
                // Missing setup/templates is retryable; sending raw keys would falsely mark delivery as successful.
                if (title == titleKey || text == bodyKey)
                {
                    batchPack = null;
                    throw new InvalidOperationException("Notification resources unavailable.");
                }
                batchPack = pack;
                var roleStatus = titleKey switch
                {
                    "notifications.role.request.submitted.title" => "submitted",
                    "notifications.role.request.approved.title" => "approved",
                    "notifications.role.request.rejected.title" => "rejected",
                    _ => null
                };
                var isHr = titleKey.StartsWith(HrRelationshipNotices.KeyPrefix, StringComparison.Ordinal);
                var isRelease = titleKey == TrackedReleaseService.TitleKey;
                var isAccount = titleKey.StartsWith(UserAccountNotices.KeyPrefix, StringComparison.Ordinal);
                var parametersJson = row.Notification.ParametersJson;
                phase = "render-notification";
                if (parametersJson.Length > 32000) throw new InvalidOperationException("Notification parameters too large.");
                using var parameters = JsonDocument.Parse(parametersJson, new JsonDocumentOptions { MaxDepth = 8 });
                var values = parameters.RootElement;
                if (values.ValueKind != JsonValueKind.Object) throw new InvalidOperationException("Invalid notification parameters.");
                var route = row.Notification.Route;
                if (roleStatus is not null)
                {
                    var noteKey = roleStatus == "submitted" ? "note" : "decisionNote";
                    if (values.TryGetProperty(noteKey, out var note) && note.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(note.GetString()))
                        text = string.Join('\n', text.Split('\n').Where(line => !line.Contains("{" + noteKey + "}", StringComparison.Ordinal)));
                    if (values.TryGetProperty("requestId", out var idValue) && idValue.ValueKind == JsonValueKind.Number && idValue.TryGetInt64(out var requestId) && requestId > 0)
                        route = (roleStatus == "submitted" ? "/app/admin/role-requests" : "/app/profile") + $"?requestId={requestId:D}";
                }
                title = Render(title, values);
                text = Render(text, values);
                if (title.Length > 500 || title.Any(character => character is '\r' or '\n')) throw new InvalidOperationException("Invalid notification title.");
                var encodedText = WebUtility.HtmlEncode(text).Replace("\r\n", "\n").Replace("\n", "<br>");
                var origin = ApplicationOrigin();
                var link = origin is not null && route.StartsWith("/app/", StringComparison.Ordinal) ? origin + route : null;
                var html = roleStatus is not null || isHr || isRelease || isAccount
                    ? RoleRequestMail.Build(roleStatus ?? (isAccount ? "account" : isHr ? "hr" : "release"), title, encodedText, link,
                        origin, key => localization.Display(key, pack), MailLogoUrl())
                    : $"<p>{encodedText}</p>" + (link is null ? "" : $"<a href=\"{WebUtility.HtmlEncode(link)}\">{WebUtility.HtmlEncode(title)}</a>");
                var eligibleRecipients = isHr ? HrRelationshipNotices.Recipients(db)
                    : isRelease ? TrackedReleaseService.Recipients(db) : null;
                if (eligibleRecipients is null || await eligibleRecipients.AnyAsync(user =>
                        user.KeycloakId == row.Notification.RecipientSubject && user.Email == row.Notification.RecipientEmail, ct))
                {
                    phase = "send-email";
                    await mail.SendApplicationNotificationAsync(row.Notification.RecipientEmail, title, html, ct);
                    delivered++;
                }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                failure = "delivery.failed";
                var details = SafeFailureDiagnostics.From(error);
                logger.LogWarning(
                    "Notification delivery failed. Phase {Phase}. DeliveryId {DeliveryId}. Attempt {Attempt}. FailureCode {FailureCode}. FailureType {FailureType}. SqlNumber {SqlNumber}. UpstreamStatus {UpstreamStatus}",
                    phase, id, row.Attempts, details.Code, details.Type, details.SqlNumber, details.UpstreamStatus);
            }
            var completed = DateTime.UtcNow;
            if (db.Database.IsRelational())
                await db.NotificationDeliveries.Where(item => item.Id == id && item.LeaseId == lease).ExecuteUpdateAsync(update => update
                    .SetProperty(item => item.DeliveredAt, failure == null ? completed : (DateTime?)null)
                    .SetProperty(item => item.FailureCode, failure).SetProperty(item => item.LeaseId, (Guid?)null)
                    .SetProperty(item => item.LeaseUntil, (DateTime?)null)
                    .SetProperty(item => item.NextAttemptAt, completed.AddMinutes(Math.Min(60, Math.Pow(2, row.Attempts)))), ct);
            else
            {
                var tracked = await db.NotificationDeliveries.SingleAsync(item => item.Id == id && item.LeaseId == lease, ct);
                tracked.DeliveredAt = failure is null ? completed : null; tracked.FailureCode = failure;
                tracked.LeaseId = null; tracked.LeaseUntil = null; tracked.NextAttemptAt = completed.AddMinutes(Math.Min(60, Math.Pow(2, row.Attempts)));
                await db.SaveChangesAsync(ct);
            }
        }
        return delivered;
    }

    private string? MailLogoUrl()
    {
        return Uri.TryCreate(configuration["Application:MailLogoUrl"], UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps && uri.UserInfo.Length == 0 && uri.Fragment.Length == 0
            ? uri.AbsoluteUri
            : null;
    }

    private string? ApplicationOrigin()
    {
        var baseUrl = configuration["Application:PublicUrl"];
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            !(uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback) ||
            uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return null;

        return uri.AbsoluteUri.TrimEnd('/');
    }

    private static string Render(string template, JsonElement values)
    {
        var result = Regex.Replace(template, @"\{([A-Za-z][A-Za-z0-9]*)\}", match =>
        {
            if (!values.TryGetProperty(match.Groups[1].Value, out var value)) throw new InvalidOperationException("Notification parameter missing.");
            return value.ValueKind switch { JsonValueKind.String => value.GetString() ?? "", JsonValueKind.Null => "",
                JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => value.GetRawText(), _ => throw new InvalidOperationException("Invalid notification parameter value.") };
        });
        if (result.Length > 32000) throw new InvalidOperationException("Rendered notification too large.");
        return result;
    }

    private async Task<bool> Claim(long id, Guid lease, CancellationToken ct)
    {
        var now = DateTime.UtcNow;
        var query = db.NotificationDeliveries.Where(row => row.Id == id && row.DeliveredAt == null && row.Attempts < 5 &&
            row.NextAttemptAt <= now && (row.LeaseUntil == null || row.LeaseUntil < now));
        if (db.Database.IsRelational())
            return await query.ExecuteUpdateAsync(update => update.SetProperty(row => row.LeaseId, lease)
                .SetProperty(row => row.LeaseUntil, now.AddMinutes(2)).SetProperty(row => row.Attempts, row => row.Attempts + 1), ct) == 1;
        await LocalClaimGate.WaitAsync(ct);
        try
        {
            var row = await query.SingleOrDefaultAsync(ct);
            if (row is null) return false;
            row.LeaseId = lease; row.LeaseUntil = now.AddMinutes(2); row.Attempts++;
            await db.SaveChangesAsync(ct); return true;
        }
        finally { LocalClaimGate.Release(); }
    }
}
