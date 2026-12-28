using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Entities.Registry;

namespace RBBH.ConnectedParties.DL.Persistence;

// Isolated read model for parity testing after the additive migration.
// Deliberately not registered in production DI or used for schema creation.
internal sealed class RegistryReadContext(DbContextOptions<RegistryReadContext> options) : DbContext(options)
{
    public IQueryable<Individual> Individuals => Set<Individual>().AsNoTracking();
    public IQueryable<RelatedPartyLink> Links => Set<RelatedPartyLink>().AsNoTracking();
    public IQueryable<RegistryMigrationMap> MigrationMap => Set<RegistryMigrationMap>().AsNoTracking();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<global::RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity>()
            .ToTable("LEGAL_ENTITIES", "dbo");
        RegistryModelConfiguration.Configure(model, Database.IsSqlServer());
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Registry parity context is read-only.");

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Registry parity context is read-only.");
}
