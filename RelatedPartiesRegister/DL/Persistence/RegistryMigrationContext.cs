using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using RBBH.ConnectedParties.DL.Entities.Registry;
using LegalEntity = RBBH.ConnectedParties.DL.Entities.LegalEntity.LegalEntity;

namespace RBBH.ConnectedParties.DL.Persistence;

/// <summary>Explicit, isolated additive schema migration. Never register this context in application DI.
/// The legacy application must be stopped for the coordinated cutover. This context does not
/// change the live application's storage model.</summary>
public sealed class RegistryMigrationContext(DbContextOptions<RegistryMigrationContext> options) : DbContext(options)
{
    public const string HistoryTable = "__RegistryMigrationHistory";

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Match the rehearsed schema, which creates no implicit FK indexes.
        builder.Conventions.Remove(typeof(ForeignKeyIndexConvention));
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        var legal = model.Entity<LegalEntity>();
        // The legacy legal table remains owned by the main context. Only its key is needed here.
        foreach (var property in typeof(LegalEntity).GetProperties())
            if (property.Name != nameof(LegalEntity.Id)) legal.Ignore(property.Name);
        legal.HasKey(x => x.Id);
        legal.Property(x => x.Id).HasColumnName("ID").ValueGeneratedNever();
        legal.ToTable("LEGAL_ENTITIES", "dbo", table => table.ExcludeFromMigrations());
        RegistryModelConfiguration.Configure(model, Database.IsSqlServer());
    }
}

public sealed class RegistryMigrationContextFactory : IDesignTimeDbContextFactory<RegistryMigrationContext>
{
    public RegistryMigrationContext CreateDbContext(string[] args)
    {
        // Do not fall back to the application connection or infer a target environment.
        var connection = Environment.GetEnvironmentVariable("REGISTRY_MIGRATION_CONNECTION_STRING");
        if (string.IsNullOrWhiteSpace(connection))
            throw new InvalidOperationException("An explicit registry migration connection is required.");
        return new RegistryMigrationContext(new DbContextOptionsBuilder<RegistryMigrationContext>()
            .UseSqlServer(connection, sql => sql.MigrationsHistoryTable(RegistryMigrationContext.HistoryTable, "dbo"))
            .Options);
    }
}
