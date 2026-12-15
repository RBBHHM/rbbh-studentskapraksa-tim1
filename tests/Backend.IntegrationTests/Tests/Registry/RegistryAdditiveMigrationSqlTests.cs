using IntegrationTests.Tests.Users;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RBBH.ConnectedParties.IoC.Extensions.Health;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.Entities.Limiti;
using RBBH.ConnectedParties.DL.Entities.Registry;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using RBBH.ConnectedParties.DL.Persistence;
using RegistryLegalEntity = RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity;

namespace IntegrationTests.Tests.Registry;

public sealed class RegistryAdditiveMigrationSqlTests
{
    [Fact]
    public void SnapshotMatchesIsolatedMigrationModel()
    {
        using var db = new RegistryMigrationContext(new DbContextOptionsBuilder<RegistryMigrationContext>()
            .UseSqlServer("Server=localhost;Database=MetadataOnly;Integrated Security=true;TrustServerCertificate=true",
                sql => sql.MigrationsHistoryTable(RegistryMigrationContext.HistoryTable, "dbo")).Options);
        Assert.False(db.Database.HasPendingModelChanges());
        Assert.Equal(3, db.Database.GetMigrations().Count());
    }

    [SqlServerFact]
    public async Task MigratesNestedFamilyAndInactiveHistoryWithStableIdsAndWorkingSequences()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(SqlServerFactAttribute.Variable))
        { InitialCatalog = "RBBH_REGISTRY_UPGRADE_" + Guid.NewGuid().ToString("N") };
        await using var legacy = new ConnectedPartiesDbContext(new DbContextOptionsBuilder<ConnectedPartiesDbContext>()
            .UseSqlServer(connection.ConnectionString).Options);
        try
        {
            await legacy.Database.MigrateAsync();
            var now = new DateTime(2026, 1, 1);
            var root = new RelatedPerson { FirstName = "Root", LastName = "Fixture", Residency = ResidencyType.NonResident,
                FBAId = "0000000001", CreatedAt = now, CreatedBy = "fixture", IsActive = true };
            var inactive = new RelatedPerson { FirstName = "Historical", LastName = "Fixture", Residency = ResidencyType.NonResident,
                FBAId = "0000000001", CreatedAt = now, CreatedBy = "fixture", IsActive = false };
            var parent = new FamilyMember { FirstName = "Parent", LastName = "Fixture", Residency = ResidencyType.NonResident,
                FBAId = "0000000002", CreatedAt = now, CreatedBy = "fixture", RelatedPerson = root };
            var child = new FamilyMember { FirstName = "Child", LastName = "Fixture", Residency = ResidencyType.NonResident,
                FBAId = "0000000003", CreatedAt = now, CreatedBy = "fixture", RelatedPerson = root, ParentFamilyMember = parent };
            var legal = new RegistryLegalEntity { Name = "Legal fixture", IsResident = false, FbaId = "0000000004",
                BasisOfConnection = "VL", CreatedAt = now, CreatedBy = "fixture" };
            legacy.AddRange(root, inactive, parent, child, legal);
            await legacy.SaveChangesAsync();

            await using var target = new RegistryMigrationContext(new DbContextOptionsBuilder<RegistryMigrationContext>()
                .UseSqlServer(connection.ConnectionString, sql => sql.MigrationsHistoryTable(RegistryMigrationContext.HistoryTable, "dbo")).Options);
            await target.Database.MigrateAsync();
            var ids = await target.Set<Individual>().AsNoTracking().ToListAsync();
            var links = await target.Set<RelatedPartyLink>().AsNoTracking().ToListAsync();
            var map = await target.Set<RegistryMigrationMap>().AsNoTracking().ToListAsync();
            Assert.Equal(4, ids.Count);
            Assert.Equal(5, links.Count);
            Assert.Equal(5, map.Count);
            Assert.Equal(2, ids.Count(i => i.FBAId == "0000000001"));
            Assert.Single(ids.Where(i => !i.IsActive));
            Assert.Contains(links, l => l.Id == root.Id && l.LinkKind == RegistryLinkKinds.Physical);
            var parentMap = Assert.Single(map.Where(m => m.SourceTable == "FAMILY_MEMBERS" && m.SourceId == parent.Id));
            var childMap = Assert.Single(map.Where(m => m.SourceTable == "FAMILY_MEMBERS" && m.SourceId == child.Id));
            var childLink = Assert.Single(links.Where(l => l.Id == childMap.LinkId));
            Assert.Equal(root.Id, childLink.RootLinkId);
            Assert.Equal(parentMap.LinkId, childLink.ParentLinkId);
            Assert.Contains(links, l => l.LegalEntityId == legal.Id && l.LinkKind == RegistryLinkKinds.Legal);
            Assert.Null(RegistryIntegrity.ValidateTree(links));

            // Actual EF-generated IDs must be above the migrated high-water marks.
            var created = new Individual { FirstName = "New", LastName = "Fixture", Residency = "NonResident",
                FBAId = "0000000005", CreatedAt = now, CreatedBy = "fixture" };
            target.Add(created);
            var createdLink = new RelatedPartyLink { IndividualId = created.Id, LinkKind = RegistryLinkKinds.Physical,
                CreatedAt = now, CreatedBy = "fixture" };
            target.Add(createdLink);
            await target.SaveChangesAsync();
            Assert.True(created.Id > ids.Max(i => i.Id));
            Assert.True(createdLink.Id > links.Max(l => l.Id));

            // Exercise the existing CLR entities against the actual normalized SQL write path.
            await using var compatible = new RegistryCompatibilityDbContext(new DbContextOptionsBuilder<ConnectedPartiesDbContext>()
                .UseSqlServer(connection.ConnectionString).Options);
            var health = new DatabaseHealthCheck(compatible);
            Assert.Equal(HealthStatus.Healthy, (await health.CheckHealthAsync(new HealthCheckContext())).Status);
            Assert.Equal(HealthStatus.Unhealthy, (await new DatabaseHealthCheck(legacy).CheckHealthAsync(new HealthCheckContext())).Status);
            await compatible.Database.ExecuteSqlRawAsync("DISABLE TRIGGER dbo.TR_REGISTRY_FAMILY_COMPAT_WRITE ON dbo.REGISTRY_FAMILY_COMPAT");
            try
            {
                Assert.Equal(HealthStatus.Unhealthy, (await health.CheckHealthAsync(new HealthCheckContext())).Status);
            }
            finally
            {
                await compatible.Database.ExecuteSqlRawAsync("ENABLE TRIGGER dbo.TR_REGISTRY_FAMILY_COMPAT_WRITE ON dbo.REGISTRY_FAMILY_COMPAT");
            }
            Assert.Equal(HealthStatus.Healthy, (await health.CheckHealthAsync(new HealthCheckContext())).Status);

            var lookupMatches = await RelatedPersonService.ImportLookupQuery(
                compatible.RelatedPersons.AsNoTracking(), ["2:0000000001"]).ToListAsync();
            Assert.Single(lookupMatches);
            Assert.All(lookupMatches, p => Assert.True(p.IsActive));
            var historicalMatches = await RelatedPersonService.ImportLookupQuery(
                compatible.RelatedPersons.IgnoreQueryFilters().AsNoTracking(), ["2:0000000001"]).ToListAsync();
            Assert.Equal(2, historicalMatches.Count);
            Assert.Contains(historicalMatches, p => !p.IsActive);
            var physical = await compatible.RelatedPersons.SingleAsync(p => p.Id == root.Id);
            physical.LastName = "Changed";
            physical.ModifiedAt = now.AddDays(1);
            await compatible.SaveChangesAsync();
            Assert.Equal("Changed", await target.Set<Individual>().AsNoTracking().Where(i => i.Id == root.Id).Select(i => i.LastName).SingleAsync());
            var newPerson = new RelatedPerson { FirstName = "Compat", LastName = "Fixture", Residency = ResidencyType.NonResident,
                FBAId = "0000000006", CreatedAt = now, CreatedBy = "fixture" };
            compatible.RelatedPersons.Add(newPerson);
            await compatible.SaveChangesAsync();
            var filtered = await RelatedPersonService.ImportLookupQuery(
                compatible.RelatedPersons.AsNoTracking(), ["2:0000000001"]).ToListAsync();
            Assert.Single(filtered);
            Assert.DoesNotContain(filtered, p => p.Id == newPerson.Id);
            var newMap = await target.Set<RegistryMigrationMap>().AsNoTracking().SingleAsync(m =>
                m.SourceTable == "RELATED_PERSONS" && m.SourceId == newPerson.Id);
            Assert.True(await target.Set<RelatedPartyLink>().AnyAsync(l => l.Id == newMap.LinkId));
            compatible.RelatedPersons.Remove(newPerson);
            await compatible.SaveChangesAsync();
            Assert.False(await target.Set<RelatedPartyLink>().AnyAsync(l => l.Id == newMap.LinkId));
            Assert.False(await target.Set<Individual>().AnyAsync(i => i.Id == newMap.IndividualId));
            Assert.True(await target.Set<RegistryMigrationMap>().AnyAsync(m => m.LinkId == newMap.LinkId));

            // Non-topology edits must work, but topology changes must still reject cycles.
            var newFamily = new FamilyMember { FirstName = "New family", LastName = "Fixture", Residency = ResidencyType.NonResident,
                FBAId = "0000000007", RelatedPersonId = root.Id, ParentFamilyMemberId = parent.Id, CreatedAt = now, CreatedBy = "fixture" };
            compatible.FamilyMembers.Add(newFamily);
            await compatible.SaveChangesAsync();
            var familyMap = await target.Set<RegistryMigrationMap>().AsNoTracking().SingleAsync(m =>
                m.SourceTable == "FAMILY_MEMBERS" && m.SourceId == newFamily.Id);
            var familyLink = await target.Set<RelatedPartyLink>().AsNoTracking().SingleAsync(l => l.Id == familyMap.LinkId);
            Assert.Equal(root.Id, familyLink.RootLinkId);
            Assert.Equal(parentMap.LinkId, familyLink.ParentLinkId);
            newFamily.LastName = "Updated family";
            newFamily.ParentFamilyMemberId = null;
            await compatible.SaveChangesAsync();
            Assert.Equal("Updated family", await target.Set<Individual>().AsNoTracking().Where(i => i.Id == familyMap.IndividualId).Select(i => i.LastName).SingleAsync());
            Assert.Null(await target.Set<RelatedPartyLink>().AsNoTracking().Where(l => l.Id == familyMap.LinkId).Select(l => l.ParentLinkId).SingleAsync());
            var cycle = await Assert.ThrowsAsync<SqlException>(() => compatible.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.REGISTRY_FAMILY_COMPAT SET PARENT_FAMILY_MEMBER_ID={child.Id} WHERE ID={parent.Id}"));
            Assert.Contains(cycle.Errors.Cast<SqlError>(), e => e.Number == 51103);
            Assert.Null(await target.Set<RelatedPartyLink>().AsNoTracking().Where(l => l.Id == parentMap.LinkId).Select(l => l.ParentLinkId).SingleAsync());
            compatible.FamilyMembers.Remove(newFamily);
            await compatible.SaveChangesAsync();
            Assert.False(await target.Set<RelatedPartyLink>().AnyAsync(l => l.Id == familyMap.LinkId));
            Assert.True(await target.Set<RegistryMigrationMap>().AnyAsync(m => m.LinkId == familyMap.LinkId));

            var legalRecord = await compatible.LegalEntities.SingleAsync(e => e.Id == legal.Id);
            legalRecord.Name = "Updated legal";
            legalRecord.ConnectedWithBank = true;
            legalRecord.Status = "Verified";
            legalRecord.ModifiedAt = now.AddDays(1);
            await compatible.SaveChangesAsync();
            var updatedLegal = await target.Set<RelatedPartyLink>().AsNoTracking().SingleAsync(l => l.LegalEntityId == legal.Id);
            Assert.Equal(true, updatedLegal.ConnectedWithBank);
            Assert.Equal("Verified", updatedLegal.Status);
            Assert.Equal("Updated legal", await compatible.LegalEntities.AsNoTracking().Where(e => e.Id == legal.Id).Select(e => e.Name).SingleAsync());
            var newLegal = new RegistryLegalEntity { Name = "New legal", IsResident = false, FbaId = "0000000008",
                BasisOfConnection = "VL", CreatedAt = now, CreatedBy = "fixture" };
            compatible.LegalEntities.Add(newLegal);
            await compatible.SaveChangesAsync();
            var legalMap = await target.Set<RegistryMigrationMap>().AsNoTracking().SingleAsync(m =>
                m.SourceTable == "LEGAL_ENTITIES" && m.SourceId == newLegal.Id);
            var limit = new Limit { LegalEntityId = newLegal.Id, TipLimita = "REG", CreatedBy = "fixture", CreatedAt = now };
            compatible.Limiti.Add(limit);
            await compatible.SaveChangesAsync();
            var dependency = await Assert.ThrowsAsync<SqlException>(() => compatible.Database.ExecuteSqlInterpolatedAsync(
                $"DELETE FROM dbo.REGISTRY_LEGAL_COMPAT WHERE ID={newLegal.Id}"));
            Assert.Contains(dependency.Errors.Cast<SqlError>(), e => e.Number == 547);
            Assert.True(await target.Set<RelatedPartyLink>().AnyAsync(l => l.Id == legalMap.LinkId));
            Assert.True(await compatible.LegalEntities.AnyAsync(e => e.Id == newLegal.Id));
            compatible.Limiti.Remove(limit);
            await compatible.SaveChangesAsync();
            compatible.LegalEntities.Remove(newLegal);
            await compatible.SaveChangesAsync();
            Assert.False(await target.Set<RelatedPartyLink>().AnyAsync(l => l.Id == legalMap.LinkId));
            Assert.True(await target.Set<RegistryMigrationMap>().AnyAsync(m => m.LinkId == legalMap.LinkId));

            var freeze = await Assert.ThrowsAsync<SqlException>(() => compatible.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.RELATED_PERSONS SET LAST_NAME=N'Blocked' WHERE ID={root.Id}"));
            Assert.Contains(freeze.Errors.Cast<SqlError>(), e => e.Number == 51109);
            // The migration is additive: legacy data is not silently deleted.
            Assert.Equal(2, await legacy.RelatedPersons.IgnoreQueryFilters().CountAsync());
            Assert.Equal(2, await legacy.FamilyMembers.IgnoreQueryFilters().CountAsync());
            Assert.Equal(1, await legacy.LegalEntities.IgnoreQueryFilters().CountAsync());
        }
        finally { await legacy.Database.EnsureDeletedAsync(); }
    }
}
