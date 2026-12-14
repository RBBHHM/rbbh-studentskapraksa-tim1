using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;

namespace IntegrationTests.Tests.LegalEntity;

public class RegistryVerificationHttpTests : AuthenticatedApiFixture
{
    internal static object Legal(string status = "Draft") => new
    {
        name = "Fixture company", isResident = false, fbaId = "12345", basisOfConnection = "VL",
        connectionDescription = "Fixture relationship", connectedWithBank = true, dateFrom = "2026-01-01", status,
        creatorSubject = "forged-creator"
    };

    internal static object Physical() => new
    {
        firstName = "Fixture", lastName = "Person", residency = 1, jmbg = "2801984175000",
        relationBasis = "VL", specialRelationBasis = "GOV",
        isIdentifiedStaff = true, dateFrom = "2026-01-01", dateTo = "2027-12-31", creatorSubject = "forged-creator"
    };

    protected async Task<long> CreateRecord(bool legal)
    {
        var response = await Client.PostAsJsonAsync(legal ? "/api/legal-entities" : "/api/related-persons", legal ? Legal() : Physical());
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt64();
    }

    protected static string VerifyRoute(bool legal, long id) => $"/api/verification/{(legal ? "legal" : "physical")}-person/{id}";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task CreatorCannotVerifyWithChangedEmailOrForgedCreatorBody(bool legal)
    {
        var id = await CreateRecord(legal);
        Client.DefaultRequestHeaders.Add("X-Email", "changed@example.test");
        var response = await Client.PostAsJsonAsync(VerifyRoute(legal, id), new { creatorSubject = "other", verifiedBy = "other" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("verification.self_denied", await response.Content.ReadAsStringAsync());
        await InDatabase(async db =>
        {
            Assert.False(await db.AuditLogs.IgnoreQueryFilters().AnyAsync(row => row.Action == "VERIFICATION_ORIGIN"));
            Assert.Empty(await db.AuditLogs.Where(row => row.Action == "VERIFY").ToListAsync());
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OtherVerifierSucceedsOnceWithOneAuditAndPeriodLockStillApplies(bool legal)
    {
        var id = await CreateRecord(legal);
        using var reviewer = NewClient("reviewer");
        await InDatabase(async db => { var period = await db.PeriodLocks.SingleAsync(); period.IsLocked = true; await db.SaveChangesAsync(); });
        Assert.Equal(HttpStatusCode.Locked, (await reviewer.PostAsync(VerifyRoute(legal, id), null)).StatusCode);
        await InDatabase(async db => { var period = await db.PeriodLocks.SingleAsync(); period.IsLocked = false; await db.SaveChangesAsync(); });
        Assert.Equal(HttpStatusCode.OK, (await reviewer.PostAsync(VerifyRoute(legal, id), null)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await reviewer.PostAsync(VerifyRoute(legal, id), null)).StatusCode);
        await InDatabase(async db =>
        {
            var audit = Assert.Single(await db.AuditLogs.Where(row => row.Action == "VERIFY").ToListAsync());

            Assert.Equal("reviewer", audit.Username);
        });
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HistoricalRecordCanBeVerifiedByAnotherUserUsingCreatedBy(bool legal)
    {
        long id = 0L;
        await InDatabase(async db =>
        {
            if (legal) { var row = new RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity { Name = "History", CreatedBy = "reviewer@example.test" }; db.LegalEntities.Add(row); id = row.Id; }
            else { var row = new RelatedPerson { FirstName = "History", CreatedBy = "reviewer@example.test" }; db.RelatedPersons.Add(row); id = row.Id; }
            await db.SaveChangesAsync();
        });
        Assert.Equal(HttpStatusCode.OK, (await Client.PostAsync(VerifyRoute(legal, id), null)).StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task HistoricalDisplayNameWorksOnlyWhenItIdentifiesOneAccount(bool duplicate)
    {
        long id = 0;
        await InDatabase(async db =>
        {
            var owner = await db.AppUsers.SingleAsync(user => user.Username == "reviewer");
            owner.FirstName = "Historical";
            owner.LastName = "Kovačević";
            if (duplicate)
            {
                var other = await db.AppUsers.SingleAsync(user => user.Username == "admin2");
                other.FirstName = owner.FirstName;
                other.LastName = "Kovacevic";
                other.IsActive = false;
            }
            var row = new RelatedPerson { FirstName = "Fixture", CreatedBy = "historical KOVACEVIC" };
            db.RelatedPersons.Add(row);
            await db.SaveChangesAsync();
            id = row.Id;
        });
        var response = await Client.PostAsync(VerifyRoute(false, id), null);
        Assert.Equal(duplicate ? HttpStatusCode.Conflict : HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SharedSectorRoleAndSeparateEditRoleAllowVerification(bool legal)
    {
        var id = await CreateRecord(legal);
        await InDatabase(async db =>
        {
            var author = await db.AppUsers.SingleAsync(user => user.Username == "creator");
            var reviewer = await db.AppUsers.SingleAsync(user => user.Username == "reviewer");
            var authorEditGrant = await db.UserRoles.SingleAsync(grant => grant.UserId == author.Id);
            authorEditGrant.IsActive = false;
            var sharedSector = new RBBH.ConnectedParties.DL.Entities.Role.Role { Name = "fixture-shared-sector" };
            db.Roles.Add(sharedSector);
            await db.SaveChangesAsync();
            db.UserRoles.AddRange(
                new RBBH.ConnectedParties.DL.Entities.Role.UserRole { UserId = author.Id, RoleId = sharedSector.Id },
                new RBBH.ConnectedParties.DL.Entities.Role.UserRole { UserId = reviewer.Id, RoleId = sharedSector.Id });
            await db.SaveChangesAsync();
        });

        using var reviewerClient = NewClient("reviewer");
        Assert.Equal(HttpStatusCode.OK, (await reviewerClient.PostAsync(VerifyRoute(legal, id), null)).StatusCode);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ReviewerWithEditPermissionFromAnotherRoleCannotVerify(bool legal)
    {
        var id = await CreateRecord(legal);
        await InDatabase(async db =>
        {
            var reviewer = await db.AppUsers.SingleAsync(user => user.Username == "reviewer");
            var assignment = await db.UserRoles.SingleAsync(grant => grant.UserId == reviewer.Id);
            var permissionIds = await db.RolePermissions.Where(row => row.RoleId == assignment.RoleId)
                .Select(row => row.PermissionId).ToListAsync();
            var otherRole = new RBBH.ConnectedParties.DL.Entities.Role.Role { Name = "other-review-team" };
            foreach (var permissionId in permissionIds)
                otherRole.RolePermissions.Add(new() { PermissionId = permissionId });
            db.Roles.Add(otherRole);
            assignment.IsActive = false;
            await db.SaveChangesAsync();
            db.UserRoles.Add(new() { UserId = reviewer.Id, RoleId = otherRole.Id });
            await db.SaveChangesAsync();
        });

        using var reviewerClient = NewClient("reviewer");
        var response = await reviewerClient.PostAsync(VerifyRoute(legal, id), null);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Contains("verification.shared_role_required", await response.Content.ReadAsStringAsync());
        await InDatabase(async db => Assert.False(await db.AuditLogs.AnyAsync(row => row.Action == "VERIFY")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnresolvedCreatorReturnsProvenanceConflictWithoutVerification(bool legal)
    {
        var id = await CreateRecord(legal);
        await InDatabase(async db =>
        {
            if (legal)
                (await db.LegalEntities.SingleAsync(row => row.Id == id)).CreatedBy = "legacy-import";
            else
                (await db.RelatedPersons.SingleAsync(row => row.Id == id)).CreatedBy = "legacy-import";
            await db.SaveChangesAsync();
        });

        using var reviewer = NewClient("reviewer");
        var response = await reviewer.PostAsync(VerifyRoute(legal, id), null);
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("verification.provenance_required", await response.Content.ReadAsStringAsync());
        await InDatabase(async db => Assert.False(await db.AuditLogs.AnyAsync(row => row.Action == "VERIFY")));
    }

    [Fact]
    public async Task StatusOverpostingCannotVerifyThroughOrdinaryLegalUpdate()
    {
        var id = await CreateRecord(true);
        var response = await Client.PutAsJsonAsync($"/api/legal-entities/{id}", Legal("Verified"));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await InDatabase(async db => Assert.Equal("Draft", (await db.LegalEntities.FindAsync(id))!.Status));
    }

    [Fact]
    public async Task PhysicalUpdateCannotOverpostVerificationOrCreator()
    {
        var id = await CreateRecord(false);
        var body = JsonSerializer.SerializeToElement(Physical());
        var values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(body)!;
        values["status"] = JsonSerializer.SerializeToElement("Verified");
        Assert.Equal(HttpStatusCode.OK, (await Client.PutAsJsonAsync($"/api/related-persons/{id}", values)).StatusCode);
        await InDatabase(async db =>
        {
            var row = (await db.RelatedPersons.FindAsync(id))!;
            Assert.Equal(RelatedPersonStatus.Draft, row.Status); Assert.Equal("creator", row.CreatedBy);
        });
    }
}
