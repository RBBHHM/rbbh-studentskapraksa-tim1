using System.Net;
using System.Net.Http.Json;
using RBBH.ConnectedParties.Exceptions;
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
    protected override bool UseSql => true;

    protected override void ConfigureServices(IServiceCollection services)
    {
        services.AddScoped<TrackedReleaseService>();
        services.AddMemoryCache();
    }

    [Fact]
    public async Task RegistrationIsIdempotentAndOnlyItRecipientsAreNotified()
    {
        await AddItAdministratorsAsync();
        var attempts = await Task.WhenAll(RegisterAsync("a"), RegisterAsync("a"));
        Assert.Single(attempts, created => created);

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
        Assert.True(await RegisterAsync("b"));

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
        var refreshed = await guest.GetFromJsonAsync<TrackedReleasePage>("api/release-notes/tracked?environment=prod");
        Assert.Equal("Deployment summary", Assert.Single(refreshed!.Items).Comment);
        Assert.Equal("Title\n\nFull body", Assert.Single(details.Commits).Message);
    }

    [Fact]
    public async Task AdministratorCanSaveFirstCommentAndReadItBack()
    {
        Assert.True(await RegisterAsync("c"));
        var releases = await Client.GetFromJsonAsync<TrackedReleasePage>("api/release-notes/tracked?environment=prod");
        var release = Assert.Single(releases!.Items);
        var url = $"api/release-notes/tracked/{release.Id}";
        using var response = await Client.PutAsJsonAsync(url, new EditReleaseNotes("  Admin comment  ", null));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var details = await Client.GetFromJsonAsync<TrackedReleaseDetails>(url);
        Assert.Equal("Admin comment", details!.Comment);
        Assert.NotNull(details.ModifiedAt);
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
        var head = new string(shaCharacter[0], 40);
        var commit = new TrackedReleaseCommit(head, "Commit");
        var input = new RegisterTrackedRelease(environment, version, head, null,
            DateTimeOffset.UtcNow.AddHours(future ? 1 : 0), duplicateCommits ? [commit, commit] : [commit]);
        Assert.Equal(400, (await Assert.ThrowsAsync<BusinessRuleException>(() => RegisterAsync(input))).Status);
        await InDatabase(async db =>
        {
            Assert.False(await db.TrackedReleases.AnyAsync());
            Assert.False(await db.Notifications.AnyAsync());
        });
    }

    [Fact]
    public async Task ARepeatedUatTagCannotSwitchToADifferentCommit()
    {
        var head = new string('a', 40);
        var moved = new string('b', 40);
        var input = new RegisterTrackedRelease("uat", "v1.2.3", head, null, DateTimeOffset.UtcNow, [new(head, "Original")]);
        Assert.True(await RegisterAsync(input));
        var changed = input with { Head = moved, Commits = [new(moved, "Moved")] };
        Assert.Equal(409, (await Assert.ThrowsAsync<BusinessRuleException>(() => RegisterAsync(changed))).Status);

        var release = await Client.GetFromJsonAsync<TrackedReleaseDetails>("api/release-notes/tracked/uat/v1.2.3");
        Assert.Equal(head, release!.Head);
        Assert.Equal("Original", Assert.Single(release.Commits).Message);
    }

    [Fact]
    public async Task MovedImageTagCreatesSeparateImmutableDeploymentRevisions()
    {
        var first = new string('a', 40);
        var second = new string('b', 40);
        foreach (var head in new[] { first, second })
        {
            var input = new RegisterTrackedRelease("uat", "v2.0.0+" + head[..12], head, null,
                DateTimeOffset.UtcNow, [new(head, "Commit")]);
            Assert.True(await RegisterAsync(input));
            Assert.False(await RegisterAsync(input));
        }
        var page = await Client.GetFromJsonAsync<TrackedReleasePage>("api/release-notes/tracked?environment=uat");
        Assert.Equal(2, page!.Items.Count);
        var legacy = await Client.GetAsync("api/release-notes?environment=uat");
        Assert.Equal(HttpStatusCode.OK, legacy.StatusCode);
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
        Assert.Equal(2, first.TotalPages);
        Assert.Equal(2, second!.TotalPages);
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

    private Task<bool> RegisterAsync(string character)
    {
        var sha = new string(character[0], 40);
        return RegisterAsync(new RegisterTrackedRelease("prod", sha, sha, null,
            DateTimeOffset.UtcNow, [new(sha, "Title\n\nFull body")]));
    }

    private async Task<bool> RegisterAsync(RegisterTrackedRelease input)
    {
        var created = false;
        await InDatabase(async db => created = await new TrackedReleaseService(db).RegisterAsync(input, default));
        return created;
    }
}
