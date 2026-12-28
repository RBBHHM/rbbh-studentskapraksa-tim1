using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.Entities.Role;
using RBBH.ConnectedParties.DL.Entities.Users;
using RBBH.ConnectedParties.Helpers.Constants;

namespace IntegrationTests.Tests.Users;

public abstract class RoleRequestFixture : AuthenticatedApiFixture
{
    protected readonly Mock<IEmailService> _mail = new();
    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<IAppUserService, AppUserService>();
        services.AddScoped<RoleRequestService>(); services.AddScoped<NotificationDispatcher>();
        services.AddSingleton<RuntimeLocalizationCache>(); services.AddOptions<RuntimeLocalizationOptions>();
        services.AddScoped<RuntimeLocalizationCatalog>();
        _mail.Setup(mail => mail.SendApplicationNotificationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        services.AddSingleton(_mail.Object);
    }

    protected async Task<long> Role(string name)
    {
        long id = 0L;
        await InDatabase(async db =>
        {
            // InMemory has no migrations; seed the same logical prerequisites explicitly.
            if (!await db.CodeListDefinitions.AnyAsync(row => row.Name == "LANGUAGE_PACKS"))
            {
                var languages = new RBBH.ConnectedParties.DL.Entities.Sifarnici.CodeListDefinition { Name = "LANGUAGES", CreatedBy = "fixture" };
                var packs = new RBBH.ConnectedParties.DL.Entities.Sifarnici.CodeListDefinition { Name = "LANGUAGE_PACKS", CreatedBy = "fixture" };
                db.CodeListDefinitions.AddRange(languages, packs);
                db.CodeLists.Add(new() { Kategorija = "LANGUAGES", Kod = "BS", Naziv = "Bosanski", KreiraoKorisnik = "fixture" });
                foreach (var outcome in new[] { "submitted", "approved", "rejected" })
                foreach (var part in new[] { "title", "body", "detail" })
                {
                    var key = $"notifications.role.request.{outcome}.{part}";
                    db.CodeLists.Add(new() { Kategorija = "LANGUAGE_PACKS", Kod = Guid.NewGuid().ToString("N"), Naziv = key,
                        Localization = new() { ResourceKey = key, LanguageCode = "BS", ResourceLabel = part == "detail" ? "Role: {roles}\nNapomena: {" + (outcome == "submitted" ? "note" : "decisionNote") + "}" : "Fixture notification " + outcome }, KreiraoKorisnik = "fixture" });
                }
                var directory = new DirectoryInfo(AppContext.BaseDirectory);
                while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RelatedPartiesRegister", "RelatedPartiesRegister.slnx")))
                    directory = directory.Parent;
                using var catalog = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory!.FullName, "RelatedPartiesRegisterPortal", "Tests", "Fixtures", "Localization", "bs.json")));
                foreach (var entry in catalog.RootElement.GetProperty("translations").EnumerateObject().Where(entry =>
                    entry.Name.StartsWith("notifications.account.") || entry.Name.StartsWith("mail.account.")))
                    db.CodeLists.Add(new() { Kategorija = "LANGUAGE_PACKS", Naziv = entry.Name,
                        Localization = new() { ResourceKey = entry.Name, LanguageCode = "BS", ResourceLabel = entry.Value.GetString() },
                        KreiraoKorisnik = "fixture" });
                await db.SaveChangesAsync();
            }
            id = (await db.Roles.SingleAsync(role => role.Name == name)).Id;
        });
        return id;
    }

    protected async Task<JsonElement> Submit(HttpClient client, string purpose = "new", long[]? roles = null, Guid? key = null)
    {
        var response = await client.PostAsJsonAsync("/api/role-requests", new
        {
            clientRequestId = key ?? Guid.NewGuid(), purpose, roleIds = roles ?? new[] { await Role(ApplicationAccessRoles.LegalPersons) },
            note = "Fixture role request", requesterSubject = "forged", requesterEmail = "forged@example.test"
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.Content.ReadFromJsonAsync<JsonElement>();
    }

}

public sealed class RoleRequestWorkflowHttpTests : RoleRequestFixture
{
    [Fact]
    public async Task AccountLifecycleDeliversSeparateNoticesAndEmailsAfterDeletion()
    {
        var initial = await Role(ApplicationAccessRoles.LegalPersons);
        var next = await Role(ApplicationAccessRoles.Limits);
        var response = await Client.PostAsJsonAsync("/api/users", new
        {
            username = "onboarded", firstName = "Test", lastName = "User",
            email = "onboarded@example.test", roleIds = new[] { initial }, isActive = true
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var id = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
        using var recipient = NewClient("onboarded");
        recipient.DefaultRequestHeaders.Add("X-Email-Verified", "false");
        using var unrelated = NewClient("unrelated");
        var inbox = await recipient.GetFromJsonAsync<JsonElement>("/api/notifications");
        Assert.Equal(2, inbox.GetProperty("total").GetInt32());
        var items = inbox.GetProperty("items").EnumerateArray().ToArray();
        Assert.Contains(items, row => row.GetProperty("titleKey").GetString() == "notifications.account.welcome.title");
        var assigned = Assert.Single(items, row => row.GetProperty("titleKey").GetString() == "notifications.account.roles.assigned.title");
        Assert.Equal(ApplicationAccessRoles.LegalPersons, assigned.GetProperty("parameters").GetProperty("roles").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await unrelated.PostAsync(
            $"/api/notifications/{assigned.GetProperty("id").GetInt64()}/read", null)).StatusCode);

        foreach (var roleId in new[] { next, next })
            Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync($"/api/users/{id}/roles", new { roleIds = new[] { roleId } })).StatusCode);
        var changedInbox = await recipient.GetFromJsonAsync<JsonElement>("/api/notifications");
        var changed = Assert.Single(changedInbox.GetProperty("items").EnumerateArray(), row =>
            row.GetProperty("titleKey").GetString() == "notifications.account.roles.changed.title");
        Assert.Equal(ApplicationAccessRoles.Limits, changed.GetProperty("parameters").GetProperty("roles").GetString());

        Assert.Equal(HttpStatusCode.OK, (await Client.DeleteAsync($"/api/users/{id}/permanent")).StatusCode);
        Assert.Equal(0, (await recipient.GetFromJsonAsync<JsonElement>("/api/notifications")).GetProperty("total").GetInt32());

        var messages = new List<(string To, string Title, string Html)>();
        _mail.Setup(mail => mail.SendApplicationNotificationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, CancellationToken>((to, title, html, _) => messages.Add((to, title, html))).Returns(Task.CompletedTask);
        await using var scope = App.Services.CreateAsyncScope();
        var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
        Assert.Equal(4, await dispatcher.DeliverBatchAsync(default));
        Assert.Equal(0, await dispatcher.DeliverBatchAsync(default));
        Assert.All(messages, message => Assert.Equal("onboarded@example.test", message.To));
        var removal = Assert.Single(messages, message => message.Title.Contains("uklanjanju", StringComparison.Ordinal));
        Assert.Contains("Hvala vam na vremenu", removal.Html);
        Assert.DoesNotContain("/app/profile", removal.Html);
    }

    [Fact]
    public async Task ChangeRequestCanRemoveExplicitRolesWithoutRemovingGuestBaseline()
    {
        using var applicant = NewClient("admin2");
        applicant.DefaultRequestHeaders.Add("X-Email-Verified", "false");
        var row = await Submit(applicant, purpose: "change", roles: []);
        Assert.Equal("pending", row.GetProperty("status").GetString());
        await InDatabase(async db =>
        {
            var user = await db.AppUsers.SingleAsync(user => user.KeycloakId == "admin2");
            Assert.True(await db.UserRoles.AnyAsync(item => item.UserId == user.Id && item.IsActive));
            Assert.Equal(user.Email, (await db.RoleRequests.SingleAsync()).Email);
        });
        var id = row.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync($"/api/role-requests/{id}/approve", new { decisionId = Guid.NewGuid(), expectedVersion = 1 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await applicant.GetAsync("/api/role-requests")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await applicant.GetAsync("/api/role-requests/options")).StatusCode);
        await InDatabase(async db =>
        {
            var user = await db.AppUsers.SingleAsync(user => user.KeycloakId == "admin2");
            Assert.False(await db.UserRoles.AnyAsync(item => item.UserId == user.Id && item.IsActive));
            Assert.True(user.IsActive); Assert.Equal(2, await db.UserRoles.CountAsync(item => item.IsActive));
        });
    }

    [Fact]
    public async Task DirectoryUserCanRequestWithoutEmailVerificationButUnknownRoleIsRejected()
    {
        using var guest = NewClient("guest"); guest.DefaultRequestHeaders.Add("X-Email-Verified", "false");
        var body = new { clientRequestId = Guid.NewGuid(), purpose = "new", roleIds = new[] { await Role(ApplicationAccessRoles.LegalPersons) } };
        Assert.Equal(HttpStatusCode.Created, (await guest.PostAsJsonAsync("/api/role-requests", body)).StatusCode);
        using var other = NewClient("other-guest");
        Assert.Equal(HttpStatusCode.BadRequest, (await other.PostAsJsonAsync("/api/role-requests", new { clientRequestId = Guid.NewGuid(), purpose = "new", roleIds = new[] { Random.Shared.NextInt64(1L << 32, 1L << 50) } })).StatusCode);
        await InDatabase(async db => { Assert.Single(db.RoleRequests); Assert.False(await db.AppUsers.AnyAsync(user => user.KeycloakId == "guest")); });
    }

    [Fact]
    public async Task GuestRequestPersistsNothingPrivilegedUntilOtherAdminApprovesMultipleRoles()
    {
        using var applicant = NewClient("new-user");
        var roles = new[] { await Role(ApplicationAccessRoles.LegalPersons), await Role(ApplicationAccessRoles.Limits) };
        var row = await Submit(applicant, roles: roles);
        await InDatabase(async db => Assert.False(await db.AppUsers.AnyAsync(user => user.KeycloakId == "new-user")));
        using var admin = NewClient("reviewer"); var id = row.GetProperty("id").GetInt64();
        var decision = new { decisionId = Guid.NewGuid(), expectedVersion = 1, note = "Approved fixture" };
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/role-requests/{id}/approve", decision)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsJsonAsync($"/api/role-requests/{id}/approve", decision)).StatusCode);
        await InDatabase(async db =>
        {
            var user = await db.AppUsers.SingleAsync(user => user.KeycloakId == "new-user");
            Assert.True(user.KeycloakSubjectConfirmed); Assert.Equal("new-user@example.test", user.Email);
            Assert.Equal(2, await db.UserRoles.CountAsync(item => item.UserId == user.Id && item.IsActive));
            Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.Action == "ROLE_REQUEST_APPROVED"));
            Assert.Equal(5, await db.Notifications.CountAsync()); Assert.Equal(5, await db.NotificationDeliveries.CountAsync());
        });
    }

    [Fact]
    public async Task SelfDecisionAndStaleDecisionAreRejectedWithoutGrantOrNotice()
    {
        var row = await Submit(Client); var id = row.GetProperty("id").GetInt64();
        var ownDecision = await Client.PostAsJsonAsync($"/api/role-requests/{id}/approve", new { decisionId = Guid.NewGuid(), expectedVersion = 1 });
        Assert.Equal(HttpStatusCode.Forbidden, ownDecision.StatusCode);
        Assert.Equal("role_request.self_decision_denied", (await ownDecision.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());

        var pending = await Client.PostAsJsonAsync("/api/role-requests", new
        { clientRequestId = Guid.NewGuid(), purpose = "new", roleIds = new[] { await Role(ApplicationAccessRoles.LegalPersons) } });
        Assert.Equal(HttpStatusCode.Conflict, pending.StatusCode);
        Assert.Equal("role_request.pending_exists", (await pending.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        using var admin = NewClient("reviewer");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/role-requests/{id}/approve", new { decisionId = Guid.NewGuid(), expectedVersion = 2 })).StatusCode);
        await InDatabase(async db => { Assert.Equal("pending", (await db.RoleRequests.SingleAsync()).Status); Assert.Equal(3, await db.Notifications.CountAsync()); });
    }

    [Fact]
    public async Task OwnerListsAndInboxDoNotExposeOtherSubjectsEvenToAdmin()
    {
        using var guest = NewClient("guest"); await Submit(guest);
        var mine = await Client.GetFromJsonAsync<JsonElement>("/api/role-requests/mine");
        Assert.Equal(0, mine.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.GetAsync("/api/role-requests")).StatusCode);
        var inbox = await Client.GetFromJsonAsync<JsonElement>("/api/notifications");
        const string countUrl = "/api/notifications/unread-count";
        Assert.Equal(inbox.GetProperty("unreadCount").GetInt32(),
            (await Client.GetFromJsonAsync<JsonElement>(countUrl)).GetProperty("unreadCount").GetInt32());
        Assert.Equal(0, (await guest.GetFromJsonAsync<JsonElement>(countUrl)).GetProperty("unreadCount").GetInt32());
        var id = inbox.GetProperty("items")[0].GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.NotFound, (await guest.PostAsync($"/api/notifications/{id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.PostAsync($"/api/notifications/{id}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await Client.PostAsync($"/api/notifications/{id}/read", null)).StatusCode);
        Assert.Equal(inbox.GetProperty("unreadCount").GetInt32() - 1,
            (await Client.GetFromJsonAsync<JsonElement>(countUrl)).GetProperty("unreadCount").GetInt32());
    }

    [Fact]
    public async Task RequestAndDecisionReplaysAreIdempotentAndRejectNeverProvisions()
    {
        using var guest = NewClient("guest"); var key = Guid.NewGuid(); var roleId = await Role(ApplicationAccessRoles.LegalPersons);
        var row = await Submit(guest, roles: [roleId], key: key); var id = row.GetProperty("id").GetInt64();
        var replay = await guest.PostAsJsonAsync("/api/role-requests", new { clientRequestId = key, purpose = "new", roleIds = new[] { roleId }, note = "Fixture role request" });
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var decision = new { decisionId = Guid.NewGuid(), expectedVersion = 1, note = "Rejected fixture" };
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync($"/api/role-requests/{id}/reject", decision)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync($"/api/role-requests/{id}/reject", decision)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await Client.PostAsJsonAsync($"/api/role-requests/{id}/approve", decision)).StatusCode);
        await InDatabase(async db => { Assert.False(await db.AppUsers.AnyAsync(user => user.KeycloakId == "guest")); Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.Action == "ROLE_REQUEST_REJECTED")); });
    }

    [Theory]
    [InlineData("approve", "approved", "Odobreno")]
    [InlineData("reject", "rejected", "Odbijeno")]
    public async Task ReviewAndDecisionEmailsOpenTheExactRequest(string action, string status, string badge)
    {
        using var applicant = NewClient("mail-applicant");
        var id = (await Submit(applicant)).GetProperty("id").GetInt64();
        var reviewerPath = $"/api/role-requests?requestId={id:D}";
        var review = await Client.GetFromJsonAsync<JsonElement>(reviewerPath);
        Assert.Equal(id, Assert.Single(review.GetProperty("items").EnumerateArray()).GetProperty("id").GetInt64());
        Assert.Equal(HttpStatusCode.Forbidden, (await applicant.GetAsync(reviewerPath)).StatusCode);

        var note = "<b>Napomena administratora</b>";
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync($"/api/role-requests/{id}/{action}",
            new { decisionId = Guid.NewGuid(), expectedVersion = 1, note })).StatusCode);
        var profilePath = $"/api/role-requests/mine?requestId={id:D}";
        var own = await applicant.GetFromJsonAsync<JsonElement>(profilePath);
        Assert.Equal(status, Assert.Single(own.GetProperty("items").EnumerateArray()).GetProperty("status").GetString());
        Assert.Equal(0, (await Client.GetFromJsonAsync<JsonElement>(profilePath)).GetProperty("total").GetInt32());

        var messages = new List<(string To, string Html)>();
        _mail.Setup(mail => mail.SendApplicationNotificationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, string, CancellationToken>((to, _, html, _) => messages.Add((to, html))).Returns(Task.CompletedTask);
        await using var scope = App.Services.CreateAsyncScope();
        Assert.Equal(action == "approve" ? 5 : 4, await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverBatchAsync(default));
        var reviewEmail = Assert.Single(messages, item => item.To == "creator@example.test").Html;
        Assert.Contains($"https://app.example.test/app/admin/role-requests?requestId={id:D}", reviewEmail);
        Assert.Contains("rbi-bank-mono-pos.png", reviewEmail);
        Assert.Contains("Amalia-Regular.woff2", reviewEmail);
        Assert.Contains("Amalia-Bold.woff2", reviewEmail);
        Assert.Contains("align=\"center\"", reviewEmail);
        Assert.Contains("Raiffeisen Bank BiH", reviewEmail);

        var decisionEmail = Assert.Single(messages, item => item.To == "mail-applicant@example.test" && item.Html.Contains($"requestId={id:D}")).Html;
        Assert.Contains($"https://app.example.test/app/profile?requestId={id:D}", decisionEmail);
        Assert.Contains(badge, decisionEmail);
        Assert.Contains("&lt;b&gt;Napomena administratora&lt;/b&gt;", decisionEmail);
        Assert.DoesNotContain(note, decisionEmail);
    }

    [Fact]
    public async Task MailFailureAndRetryNeverRepeatGrantsOrDecisionAudit()
    {
        using var guest = NewClient("guest"); var row = await Submit(guest); var id = row.GetProperty("id").GetInt64();
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync($"/api/role-requests/{id}/approve", new { decisionId = Guid.NewGuid(), expectedVersion = 1 })).StatusCode);
        _mail.Setup(mail => mail.SendApplicationNotificationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("private transport detail"));
        await using (var scope = App.Services.CreateAsyncScope()) Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverBatchAsync(default));
        await InDatabase(async db => { foreach (var delivery in await db.NotificationDeliveries.ToListAsync()) delivery.NextAttemptAt = DateTime.UtcNow.AddMinutes(-1); await db.SaveChangesAsync(); });
        _mail.Setup(mail => mail.SendApplicationNotificationAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        await using (var scope = App.Services.CreateAsyncScope()) Assert.Equal(5, await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverBatchAsync(default));
        await using (var scope = App.Services.CreateAsyncScope()) Assert.Equal(0, await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverBatchAsync(default));
        await InDatabase(async db =>
        {
            var user = await db.AppUsers.SingleAsync(user => user.KeycloakId == "guest");
            Assert.Equal(1, await db.UserRoles.CountAsync(item => item.UserId == user.Id && item.IsActive));
            Assert.Equal(1, await db.AuditLogs.CountAsync(item => item.Action == "ROLE_REQUEST_APPROVED"));
            Assert.Equal(5, await db.NotificationDeliveries.CountAsync(item => item.DeliveredAt != null));
        });
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task PendingGuestRequestReconcilesOnlyUnlinkedDirectoryAccount(bool confirmed, bool approved)
    {
        using var applicant = NewClient("pending-directory-user");
        var roleId = await Role(ApplicationAccessRoles.LegalPersons);
        var row = await Submit(applicant, roles: [roleId]);
        var id = row.GetProperty("id").GetInt64();
        long localId = 0;
        await InDatabase(async db =>
        {
            var user = new AppUser { Username = "pending-directory-user", KeycloakId = "legacy-identifier",
                KeycloakSubjectConfirmed = confirmed, FirstName = "Test", LastName = "User",
                Email = "pending-directory-user@example.test", CreatedBy = "fixture" };
            db.AppUsers.Add(user);
            await db.SaveChangesAsync();
            localId = user.Id;
        });
        var response = await Client.PostAsJsonAsync($"/api/role-requests/{id}/approve",
            new { decisionId = Guid.NewGuid(), expectedVersion = 1 });
        Assert.Equal(approved ? HttpStatusCode.OK : HttpStatusCode.Conflict, response.StatusCode);
        await InDatabase(async db =>
        {
            var user = await db.AppUsers.SingleAsync(item => item.Id == localId);
            Assert.Equal(approved ? "pending-directory-user" : "legacy-identifier", user.KeycloakId);
            Assert.Equal(approved, await db.UserRoles.AnyAsync(item => item.UserId == localId &&
                item.RoleId == roleId && item.IsActive));
            Assert.Equal(approved ? "approved" : "pending", (await db.RoleRequests.SingleAsync()).Status);
        });
    }

    [Fact]
    public async Task RecreatedSubjectCannotInheritConfirmedEmailOwnersPrivileges()
    {
        using var guest = NewClient("recreated"); guest.DefaultRequestHeaders.Add("X-Email", "creator@example.test");
        var row = await Submit(guest); var id = row.GetProperty("id").GetInt64(); using var admin = NewClient("reviewer");
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync($"/api/role-requests/{id}/approve", new { decisionId = Guid.NewGuid(), expectedVersion = 1 })).StatusCode);
        await InDatabase(async db => Assert.False(await db.AppUsers.AnyAsync(user => user.KeycloakId == "recreated")));
    }

    [Fact]
    public async Task ActiveDatabaseCatalogRoleWorksWithoutAProviderRoleOrHardcodedAllowList()
    {
        var id = Random.Shared.NextInt64(1L << 32, 1L << 50);
        await InDatabase(async db =>
        {
            db.Roles.Add(new Role { Id = id, Name = "Fixture custom application role" });
            db.RolePermissions.Add(new RolePermission { RoleId = id, PermissionId = (await db.Permissions.SingleAsync(item => item.Code == ApplicationPermissions.LegalPersonsCreate)).Id });
            await db.SaveChangesAsync();
        });
        using var guest = NewClient("custom-role-user"); var row = await Submit(guest, roles: [id]);
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsJsonAsync($"/api/role-requests/{row.GetProperty("id").GetInt64()}/approve", new { decisionId = Guid.NewGuid(), expectedVersion = 1 })).StatusCode);
        var response = await guest.PostAsJsonAsync("/api/legal-entities", new { name = "Fixture", isResident = false, fbaId = "456", basisOfConnection = "VL", connectionDescription = "Fixture relation", connectedWithBank = true, dateFrom = "2026-01-01" });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    [Fact]
    public async Task AnonymousAndInactiveIdentitiesCannotUseWorkflowRoutes()
    {
        using var anonymous = NewClient("anonymous");
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/role-requests/options")).StatusCode);
        await InDatabase(async db => { (await db.AppUsers.SingleAsync(user => user.KeycloakId == "creator")).IsActive = false; await db.SaveChangesAsync(); });
        Assert.Equal(HttpStatusCode.Forbidden, (await Client.GetAsync("/api/role-requests/mine")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Client.GetAsync("/api/notifications")).StatusCode);
    }
}
