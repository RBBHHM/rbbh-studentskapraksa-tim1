using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.Entities.Role;
using RBBH.ConnectedParties.DL.Entities.Users;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Helpers.Constants;

namespace IntegrationTests.Tests.Operations;

public sealed class TrackedReleaseHttpTests : AuthenticatedApiFixture
{
    private const string Token = "fixture-release-token-at-least-32-characters";

    protected override bool UseSql => true;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<TrackedReleaseService>();
        services.AddMemoryCache();
        services.AddHttpClient<GitHubReleaseNotesService>();
    }

    [Fact]
    public async Task IngestionIsProtectedAndIdempotentAndOnlyItRecipientsAreNotified()
    {
        await AddItAdministratorsAsync();
        App.Configuration["ReleaseNotes:IngestToken"] = Token;
        using var automation = NewClient("anonymous");
        Assert.Equal(HttpStatusCode.Unauthorized, (await Register(automation, "a", "wrong")).StatusCode);

        var attempts = await Task.WhenAll(Register(automation, "a", Token), Register(automation, "a", Token));
        var receipts = await Task.WhenAll(attempts.Select(response => response.Content.ReadFromJsonAsync<JsonElement>()));
        Assert.Single(receipts, receipt => receipt.GetProperty("created").GetBoolean());
        Assert.All(attempts, response => Assert.Equal(HttpStatusCode.OK, response.StatusCode));

        await InDatabase(async db =>
        {
            var notice = Assert.Single(await db.Notifications.Include(item => item.Delivery).ToListAsync());
            Assert.Equal("active-it", notice.RecipientSubject);
            Assert.NotNull(notice.Delivery);
            Assert.Equal(1, await db.TrackedReleases.CountAsync());
        });
    }

    [Fact]
    public async Task ItAdministratorCanEditNotesButGuestCannotAndConcurrentEditIsProtected()
    {
        await AddItAdministratorsAsync();
        App.Configuration["ReleaseNotes:IngestToken"] = Token;
        using var automation = NewClient("anonymous");
        Assert.Equal(HttpStatusCode.OK, (await Register(automation, "b", Token)).StatusCode);

        using var guest = NewClient("regular-guest");
        var releases = await guest.GetFromJsonAsync<TrackedReleasePage>("api/release-notes/tracked?environment=prod");
        var release = Assert.Single(releases!.Items);
        Assert.Equal(1, release.CommitCount);
        var url = $"api/release-notes/tracked/{release.Id}";
        Assert.Equal(HttpStatusCode.Forbidden, (await guest.PutAsJsonAsync(url, new { comment = "Denied" })).StatusCode);

        using var editor = NewClient("active-it");
        Assert.Equal(HttpStatusCode.Forbidden, (await editor.GetAsync("api/audit-logs")).StatusCode);
        var updated = await editor.PutAsJsonAsync(url, new EditReleaseNotes("Deployment summary", null));
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await editor.PutAsJsonAsync(url, new EditReleaseNotes("Stale edit", null))).StatusCode);
        var details = await guest.GetFromJsonAsync<TrackedReleaseDetails>(url);
        Assert.Equal("Deployment summary", details!.Comment);
        Assert.Equal("Title\n\nFull body", Assert.Single(details.Commits).Message);
    }

    [Fact]
    public void MigrationSnapshotMatchesSqlServerModel()
    {
        using var db = new ConnectedPartiesDbContext(new DbContextOptionsBuilder<ConnectedPartiesDbContext>()
            .UseSqlServer("Server=unused;Database=unused").Options);
        Assert.False(db.Database.HasPendingModelChanges());
    }

    private async Task AddItAdministratorsAsync()
    {
        await InDatabase(async db =>
        {
            var role = await db.Roles.SingleAsync(row => row.Name == ApplicationAccessRoles.ItAdmin);
            foreach (var active in new[] { true, false })
            {
                var subject = active ? "active-it" : "inactive-it";
                var user = new AppUser { Username = subject, KeycloakId = subject, KeycloakSubjectConfirmed = true,
                    Email = subject + "@example.test", IsActive = active };
                db.AppUsers.Add(user);
                db.UserRoles.Add(new UserRole { UserId = user.Id, RoleId = role.Id });
            }
            await db.SaveChangesAsync();
        });
    }

    private static async Task<HttpResponseMessage> Register(HttpClient client, string character, string token)
    {
        var sha = new string(character[0], 40);
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/release-events")
        {
            Content = JsonContent.Create(new RegisterTrackedRelease("prod", sha, sha, new string('0', 40),
                DateTimeOffset.UtcNow, [new(sha, "Title\n\nFull body")]))
        };
        request.Headers.Add("X-Release-Token", token);
        return await client.SendAsync(request);
    }
}
