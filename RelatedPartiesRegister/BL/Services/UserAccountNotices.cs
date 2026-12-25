using System.Text.Json;
using RBBH.ConnectedParties.DL.Entities.Notifications;
using RBBH.ConnectedParties.DL.Entities.Users;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.BL.Services;

internal static class UserAccountNotices
{
    internal const string KeyPrefix = "notifications.account.";

    internal static void Welcome(ConnectedPartiesDbContext db, AppUser user) => Add(db, user, "welcome");

    internal static void RolesChanged(ConnectedPartiesDbContext db, AppUser user, IEnumerable<string> previous, IEnumerable<string> current)
    {
        var before = previous.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var after = current.ToArray();
        if (before.SetEquals(after)) return;
        var change = after.Length == 0 ? "roles.removed" : before.Count == 0 ? "roles.assigned" : "roles.changed";
        Add(db, user, change, string.Join(", ", after.Order(StringComparer.OrdinalIgnoreCase)));
    }

    internal static void Deactivated(ConnectedPartiesDbContext db, AppUser user) => Add(db, user, "deactivated");
    internal static void Reactivated(ConnectedPartiesDbContext db, AppUser user) => Add(db, user, "reactivated");
    internal static void Deleted(ConnectedPartiesDbContext db, AppUser user) => Add(db, user, "deleted", emailOnly: true);

    private static void Add(ConnectedPartiesDbContext db, AppUser user, string change, string roles = "", bool emailOnly = false)
    {
        if (string.IsNullOrWhiteSpace(user.Email)) return;

        // Bind pending inbox notices to the account until its SSO subject is automatically linked.
        // Removal mail remains addressable after the account row has been deleted.
        db.Notifications.Add(new ApplicationNotification
        {
            RecipientApplicationUserId = emailOnly ? null : user.Id,
            RecipientEmail = user.Email,
            EventKey = $"account:{user.Id}:{change}:{Guid.NewGuid():N}",
            TitleKey = KeyPrefix + change + ".title",
            BodyKey = KeyPrefix + change + ".body",
            ParametersJson = JsonSerializer.Serialize(new { name = user.FirstName, roles }),
            Route = emailOnly || change == "deactivated" ? "" : "/app/profile",
            Delivery = new NotificationDelivery()
        });
    }
}
