using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IntegrationTests.Infrastructure;
using RBBH.ConnectedParties.DL.Entities.Audit;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;

namespace IntegrationTests.Tests.Operations;

public sealed class AuditProjectionHttpTests : AuthenticatedApiFixture
{
    protected override bool UseSql => true;

    [Theory]
    [InlineData("")]
    [InlineData("&includeSummary=true")]
    [InlineData("&includeSummary=false")]
    public async Task SummaryFlagDoesNotChangeAuditSnapshotsOrReferenceMappings(string option)
    {
        long personId = 0, otherId = 0;
        await InDatabase(async db =>
        {
            var person = new RelatedPerson { FirstName = "Historical", LastName = "Person", IsActive = false, CreatedBy = "fixture" };
            var other = new RelatedPerson { FirstName = "Current", LastName = "Person", CreatedBy = "fixture" };
            db.RelatedPersons.AddRange(person, other);
            await db.SaveChangesAsync();
            (personId, otherId) = (person.Id, other.Id);
            db.AuditLogs.Add(new AuditLog
            {
                TableName = "RelatedPerson", Action = "UPDATE", Username = "fixture", Timestamp = DateTime.UtcNow,
                OldValues = JsonSerializer.Serialize(new { RelatedPersonId = personId }),
                NewValues = JsonSerializer.Serialize(new { RelatedToPersonId = otherId })
            });
            await db.SaveChangesAsync();
        });

        var result = await Client.GetFromJsonAsync<JsonElement>("api/audit-logs?page=1&pageSize=25&search=fixture" + option);
        var row = Assert.Single(result.GetProperty("logs").EnumerateArray());
        Assert.Contains(personId.ToString(), row.GetProperty("oldValues").GetString());
        Assert.Contains(otherId.ToString(), row.GetProperty("newValues").GetString());
        Assert.Equal(option.EndsWith("false", StringComparison.Ordinal), row.GetProperty("changeSummary").ValueKind == JsonValueKind.Null);
        var names = result.GetProperty("referenceNames");
        Assert.Equal("Historical Person", names.GetProperty("RelatedPersonId").GetProperty(personId.ToString()).GetString());
        Assert.Equal("Current Person", names.GetProperty("RelatedToPersonId").GetProperty(otherId.ToString()).GetString());
    }

    [Fact]
    public async Task GuestCannotAccessTheOptimizedAuditProjection()
    {
        using var guest = NewClient("guest");
        using var response = await guest.GetAsync("api/audit-logs?page=1&pageSize=25&includeSummary=false");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
