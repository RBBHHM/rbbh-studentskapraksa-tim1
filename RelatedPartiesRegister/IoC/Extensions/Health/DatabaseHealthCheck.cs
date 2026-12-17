using RBBH.ConnectedParties.DL.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace RBBH.ConnectedParties.IoC.Extensions.Health;

public sealed class DatabaseHealthCheck(ConnectedPartiesDbContext database) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (!database.Database.IsRelational())
                return HealthCheckResult.Healthy("Lokalna in-memory baza je dostupna.");

            if (!await database.Database.CanConnectAsync(cancellationToken))
                return HealthCheckResult.Unhealthy("Konfigurisana baza nije dostupna.");
            // Inspection only: readiness never creates tables or applies DDL.
            if (database is RegistryCompatibilityDbContext normalized)
            {
                await using var legacy = new ConnectedPartiesDbContext(normalized.LegacyOptions);
                if ((await legacy.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
                    return HealthCheckResult.Unhealthy("Osnovna baza zahtijeva odobrenu migraciju.");
                await using var registry = new RegistryMigrationContext(new DbContextOptionsBuilder<RegistryMigrationContext>()
                    .UseSqlServer(database.Database.GetConnectionString()!,
                        sql => sql.MigrationsHistoryTable(RegistryMigrationContext.HistoryTable, "dbo")).Options);
                if ((await registry.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
                    return HealthCheckResult.Unhealthy("Normalizovani registar zahtijeva odobrene migracije.");
                var ready = await database.Database.SqlQueryRaw<int>("""
                    SELECT CAST(CASE WHEN OBJECT_ID(N'dbo.REGISTRY_PHYSICAL_COMPAT', N'V') IS NOT NULL
                        AND OBJECT_ID(N'dbo.REGISTRY_FAMILY_COMPAT', N'V') IS NOT NULL
                        AND OBJECT_ID(N'dbo.REGISTRY_LEGAL_COMPAT', N'V') IS NOT NULL
                        AND OBJECT_ID(N'dbo.TR_REGISTRY_PHYSICAL_COMPAT_WRITE', N'TR') IS NOT NULL
                        AND OBJECT_ID(N'dbo.TR_REGISTRY_FAMILY_COMPAT_WRITE', N'TR') IS NOT NULL
                        AND OBJECT_ID(N'dbo.TR_REGISTRY_LEGAL_COMPAT_WRITE', N'TR') IS NOT NULL
                        AND OBJECT_ID(N'dbo.ValidateRegistryGraph', N'P') IS NULL
                        AND OBJECT_ID(N'dbo.INDIVIDUALS', N'U') IS NOT NULL
                        AND OBJECT_ID(N'dbo.RELATED_PARTY_LINKS', N'U') IS NOT NULL
                        AND OBJECT_ID(N'dbo.REGISTRY_MIGRATION_MAP', N'U') IS NOT NULL
                        AND OBJECT_ID(N'dbo.IndividualsIdSequence', N'SO') IS NOT NULL
                        AND OBJECT_ID(N'dbo.RelatedPartyLinksIdSequence', N'SO') IS NOT NULL
                        AND (SELECT COUNT(*) FROM sys.triggers WHERE is_disabled=0 AND object_id IN (
                            OBJECT_ID(N'dbo.TR_REGISTRY_PHYSICAL_COMPAT_WRITE', N'TR'),
                            OBJECT_ID(N'dbo.TR_REGISTRY_FAMILY_COMPAT_WRITE', N'TR'),
                            OBJECT_ID(N'dbo.TR_REGISTRY_LEGAL_COMPAT_WRITE', N'TR'),
                            OBJECT_ID(N'dbo.TR_LEGAL_ENTITIES_REGISTRY_FREEZE', N'TR'))) = 4
                        AND (
                            (OBJECT_ID(N'dbo.RELATED_PERSONS', N'U') IS NULL
                             AND OBJECT_ID(N'dbo.FAMILY_MEMBERS', N'U') IS NULL)
                            OR
                            (OBJECT_ID(N'dbo.RELATED_PERSONS', N'U') IS NOT NULL
                             AND OBJECT_ID(N'dbo.FAMILY_MEMBERS', N'U') IS NOT NULL
                             AND (SELECT COUNT(*) FROM sys.triggers WHERE is_disabled=0 AND object_id IN (
                                 OBJECT_ID(N'dbo.TR_RELATED_PERSONS_REGISTRY_FREEZE', N'TR'),
                                 OBJECT_ID(N'dbo.TR_FAMILY_MEMBERS_REGISTRY_FREEZE', N'TR'))) = 2)
                        )
                        THEN 1 ELSE 0 END AS int) AS [Value]
                    """).SingleAsync(cancellationToken);
                if (ready != 1)
                    return HealthCheckResult.Unhealthy("Normalizovani registar nema kompletnu strukturu.");
            }
            else
            {
                if ((await database.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
                    return HealthCheckResult.Unhealthy("Baza zahtijeva odobrenu migraciju prije pokretanja saobraćaja.");
                var migrated = await database.Database.SqlQueryRaw<int>("""
                    SELECT CAST(CASE WHEN OBJECT_ID(N'dbo.INDIVIDUALS', N'U') IS NOT NULL
                        OR OBJECT_ID(N'dbo.RELATED_PARTY_LINKS', N'U') IS NOT NULL
                        THEN 1 ELSE 0 END AS int) AS [Value]
                    """).SingleAsync(cancellationToken);
                if (migrated != 0)
                    return HealthCheckResult.Unhealthy("Nova struktura registra postoji; potrebno je dovršiti kontrolisani prelazak.");
            }
            return HealthCheckResult.Healthy("Konfigurisana baza i migracije su dostupne.");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception exception)
        {
            return HealthCheckResult.Unhealthy("Provjera baze nije uspjela.", data: new Dictionary<string, object> { ["failureType"] = exception.GetType().Name });
        }
    }
}
