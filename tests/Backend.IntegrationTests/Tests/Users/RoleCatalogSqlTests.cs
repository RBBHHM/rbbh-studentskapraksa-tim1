using System.Net;
using System.Net.Http.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.DTO.Roles;
using RBBH.ConnectedParties.DL.Persistence;

namespace IntegrationTests.Tests.Users;

public sealed class RoleCatalogSqlTests : RoleCatalogFixture
{
    protected override bool UseSql => true;

    [SqlServerFact]
    public async Task ConcurrentCatalogUpdatesCommitOneVersionAndOneAudit()
    {
        var role = await CreateCatalog(); using var other = NewClient("reviewer");
        var input = new UpdateRoleCatalogDTO("Concurrent", "Retained", true, role.Version, []);
        var results = await Task.WhenAll(Client.PutAsJsonAsync($"/api/role-catalog/{role.Id}", input), other.PutAsJsonAsync($"/api/role-catalog/{role.Id}", input));
        Assert.Single(results, row => row.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, row => row.StatusCode == HttpStatusCode.Conflict);
        await InDatabase(async db =>
        {
            Assert.True((await db.Roles.SingleAsync(row => row.Id == role.Id)).ModifiedAt > role.Version);
            Assert.Empty(await db.RolePermissions.Where(row => row.RoleId == role.Id).ToListAsync());
            Assert.Equal(1, await db.AuditLogs.CountAsync(row => row.Action == "ROLE_CATALOG_UPDATE"));
        });
    }

    [SqlServerFact]
    public async Task CatalogAuditFailureRollsBackDefinitionAndPermissionRemoval()
    {
        var role = await CreateCatalog();
        await InDatabase(db => db.Database.ExecuteSqlRawAsync("""
            CREATE TRIGGER FixtureRejectCatalogAudit ON AUDIT_LOGS AFTER INSERT AS
            BEGIN IF EXISTS(SELECT 1 FROM inserted WHERE Action = 'ROLE_CATALOG_UPDATE') THROW 51000, 'fixture audit failure', 1; END
            """));
        Assert.Equal(HttpStatusCode.InternalServerError, (await Client.PutAsJsonAsync($"/api/role-catalog/{role.Id}", new UpdateRoleCatalogDTO("Changed", null, false, role.Version, []))).StatusCode);
        await InDatabase(async db =>
        {
            var stored = await db.Roles.SingleAsync(row => row.Id == role.Id);
            Assert.Equal(role.Name, stored.Name); Assert.True(stored.IsActive); Assert.Null(stored.ModifiedAt);
            Assert.Equal(role.PermissionIds, await db.RolePermissions.Where(row => row.RoleId == role.Id).Select(row => row.PermissionId).ToArrayAsync());
            Assert.Single(db.AuditLogs);
        });
    }

    [SqlServerFact]
    public async Task CatalogUpgradeRetainsExistingRoleAndGrantAndRejectsNormalizedDuplicateWithoutDeletingData()
    {
        foreach (var duplicate in new[] { false, true })
        {
            var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(SqlServerFactAttribute.Variable))
            { InitialCatalog = "RBBH_ROLE_UPGRADE_" + Guid.NewGuid().ToString("N") };
            await using var db = new ConnectedPartiesDbContext(new DbContextOptionsBuilder<ConnectedPartiesDbContext>().UseSqlServer(connection.ConnectionString).Options);
            try
            {
                await db.GetService<IMigrator>().MigrateAsync("20261103083033_EnforceOpaqueSubjectComparisons");
                var roleId = Guid.NewGuid(); var permissionId = Guid.NewGuid();
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Roles(Id,Name,IsActive,CreatedAt,CreatedBy) VALUES({roleId},{"existing-role"},{true},{DateTime.UtcNow},{"original"})");
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Permissions(Id,Code,Module,Description,IsActive) VALUES({permissionId},{"FIXTURE_VIEW"},{"fixture"},{"Original description"},{true})");
                await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO RolePermissions(RoleId,PermissionId) VALUES({roleId},{permissionId})");
                if (duplicate)
                {
                    await db.Database.ExecuteSqlInterpolatedAsync($"INSERT INTO Roles(Id,Name,IsActive,CreatedAt,CreatedBy) VALUES({Guid.NewGuid()},{" existing-role"},{true},{DateTime.UtcNow},{"original"})");
                    var error = await Assert.ThrowsAsync<SqlException>(() => db.Database.MigrateAsync()); Assert.Equal(51010, error.Number);
                    Assert.Equal(2, await db.Database.SqlQueryRaw<int>("SELECT COUNT(*) AS Value FROM Roles").SingleAsync());
                    Assert.DoesNotContain(await db.Database.GetAppliedMigrationsAsync(), name => name.EndsWith("AddAdministrativeRoleCatalog"));
                }
                else
                {
                    await db.Database.MigrateAsync();
                    var role = await db.Roles.SingleAsync(row => row.Name == "existing-role"); Assert.True(role.Id > 0); Assert.Equal("existing-role", role.Name);
                    Assert.Null(role.ModifiedAt);
                    var grant = await db.RolePermissions.SingleAsync(row => row.RoleId == role.Id);
                    Assert.Equal(role.Id, grant.RoleId);
                    Assert.Equal((await db.Permissions.SingleAsync(row => row.Code == "FIXTURE_VIEW")).Id, grant.PermissionId);
                    Assert.Equal("original", role.CreatedBy);
                    Assert.Equal(new[] { "ID", "IS_ACTIVE", "NAME", "CREATED_BY", "CREATED_AT", "MODIFIED_BY", "MODIFIED_AT" },
                        await db.Database.SqlQueryRaw<string>("""
                            SELECT name AS [Value] FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.ROLES') ORDER BY column_id
                            """).ToArrayAsync());
                    Assert.Equal(new[] { "ID", "IS_ACTIVE", "MODULE", "CODE" },
                        await db.Database.SqlQueryRaw<string>("""
                            SELECT name AS [Value] FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.PERMISSIONS') ORDER BY column_id
                            """).ToArrayAsync());
                }
            }
            finally { await db.Database.EnsureDeletedAsync(); }
        }
    }
}
