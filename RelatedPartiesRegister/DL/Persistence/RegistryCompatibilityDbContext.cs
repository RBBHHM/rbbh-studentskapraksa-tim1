using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using LegalEntity = RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity;

namespace RBBH.ConnectedParties.DL.Persistence;

/// <summary>
/// Keeps the existing application contracts while redirecting registry CRUD and
/// queries to the normalized identity/link storage. Views have explicit INSTEAD OF
/// triggers; the legacy source tables are not written. The main context continues
/// to own historical migrations, and this context never applies migrations.
/// </summary>
public sealed class RegistryCompatibilityDbContext(DbContextOptions<ConnectedPartiesDbContext> options)
    : ConnectedPartiesDbContext(options)
{
    internal DbContextOptions<ConnectedPartiesDbContext> LegacyOptions => options;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        if (!Database.IsSqlServer())
            throw new NotSupportedException("Normalized registry storage requires SQL Server.");
        modelBuilder.Entity<RelatedPerson>().ToTable("REGISTRY_PHYSICAL_COMPAT", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.UseSqlOutputClause(false);
        });
        modelBuilder.Entity<FamilyMember>().ToTable("REGISTRY_FAMILY_COMPAT", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.UseSqlOutputClause(false);
        });
        modelBuilder.Entity<LegalEntity>().ToTable("REGISTRY_LEGAL_COMPAT", "dbo", table =>
        {
            table.ExcludeFromMigrations();
            table.UseSqlOutputClause(false);
        });
    }
}
