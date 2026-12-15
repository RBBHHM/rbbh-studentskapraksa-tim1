using IntegrationTests.Tests.Users;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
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
        Assert.Single(db.Database.GetMigrations());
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

            // The migration is additive: legacy data is not silently deleted.
            Assert.Equal(2, await legacy.RelatedPersons.IgnoreQueryFilters().CountAsync());
            Assert.Equal(2, await legacy.FamilyMembers.IgnoreQueryFilters().CountAsync());
            Assert.Equal(1, await legacy.LegalEntities.IgnoreQueryFilters().CountAsync());
        }
        finally { await legacy.Database.EnsureDeletedAsync(); }
    }
}
