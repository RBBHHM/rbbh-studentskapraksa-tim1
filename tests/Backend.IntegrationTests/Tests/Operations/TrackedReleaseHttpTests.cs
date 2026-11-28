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

    [Theory]
    [InlineData("staging", "v1.2.3", "a", false, false)]
    [InlineData("uat", "1.2.3", "a", false, false)]
    [InlineData("prod", "v1.2.3", "a", false, false)]
    [InlineData("uat", "v1.2.3", "z", false, false)]
    [InlineData("uat", "v1.2.3", "a", true, false)]
    [InlineData("uat", "v1.2.3", "a", false, true)]
    public async Task InvalidReleaseDoesNotCreateNotesOrSendNotices(string environment, string version,
        string shaCharacter, bool duplicateCommits, bool future)
    {
        App.Configuration["ReleaseNotes:IngestToken"] = Token;
        using var automation = NewClient("anonymous");
        var head = new string(shaCharacter[0], 40);
        var commit = new TrackedReleaseCommit(head, "Commit");
        using var response = await Register(automation, new RegisterTrackedRelease(environment, version, head, null,
            DateTimeOffset.UtcNow.AddHours(future ? 1 : 0), duplicateCommits ? [commit, commit] : [commit]), Token);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await InDatabase(async db =>
        {
            Assert.False(await db.TrackedReleases.AnyAsync());
            Assert.False(await db.Notifications.AnyAsync());
        });
    }

    [Fact]
    public async Task ARepeatedUatTagCannotSwitchToADifferentCommit()
    {
        App.Configuration["ReleaseNotes:IngestToken"] = Token;
        using var automation = NewClient("anonymous");
        var head = new string('a', 40);
        var moved = new string('b', 40);
        var input = new RegisterTrackedRelease("uat", "v1.2.3", head, null, DateTimeOffset.UtcNow, [new(head, "Original")]);
        using var created = await Register(automation, input, Token);
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        using var conflict = await Register(automation, input with { Head = moved, Commits = [new(moved, "Moved")] }, Token);
        Assert.Equal(HttpStatusCode.Conflict, conflict.StatusCode);

        var release = await Client.GetFromJsonAsync<TrackedReleaseDetails>("api/release-notes/tracked/uat/v1.2.3");
        Assert.Equal(head, release!.Head);
        Assert.Equal("Original", Assert.Single(release.Commits).Message);
    }

    [Theory]
    [InlineData("staging", 1)]
    [InlineData("uat", 0)]
    [InlineData("prod", 1000001)]
    public async Task InvalidReleasePageIsRejected(string environment, int page)
    {
        using var response = await Client.GetAsync($"api/release-notes/tracked?environment={environment}&page={page}");
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task PaginationIsStableForEqualTimestampsAndDoesNotMixEnvironments()
    {
        var created = DateTimeOffset.UtcNow;
        var head = new string('a', 40);
        await InDatabase(async db =>
        {
            db.TrackedReleases.AddRange(Enumerable.Range(1, 21).Select(number => new RBBH.ConnectedParties.DL.Entities.Notifications.TrackedRelease
            { Environment = "uat", Version = $"v1.2.{number}", Head = head, CreatedAt = created }));
            db.TrackedReleases.Add(new() { Environment = "prod", Version = head, Head = head, CreatedAt = created });
            await db.SaveChangesAsync();
        });

        var first = await Client.GetFromJsonAsync<TrackedReleasePage>("api/release-notes/tracked?environment=uat&page=1");
        var second = await Client.GetFromJsonAsync<TrackedReleasePage>("api/release-notes/tracked?environment=uat&page=2");
        var prod = await Client.GetFromJsonAsync<TrackedReleasePage>("api/release-notes/tracked?environment=prod");
        Assert.Equal(20, first!.Items.Count);
        Assert.True(first.HasNext);
        Assert.Equal(first.Items.OrderByDescending(row => row.Id), first.Items);
        Assert.True(Assert.Single(second!.Items).Id < first.Items[^1].Id);
        Assert.False(second.HasNext);
        Assert.Equal(head, Assert.Single(prod!.Items).Version);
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
        return await Register(client, new RegisterTrackedRelease("prod", sha, sha, new string('0', 40),
            DateTimeOffset.UtcNow, [new(sha, "Title\n\nFull body")]), token);
    }

    private static async Task<HttpResponseMessage> Register(HttpClient client, RegisterTrackedRelease input, string token)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/release-events")
        {
            Content = JsonContent.Create(input)
        };
        request.Headers.Add("X-Release-Token", token);
        return await client.SendAsync(request);
    }
}
