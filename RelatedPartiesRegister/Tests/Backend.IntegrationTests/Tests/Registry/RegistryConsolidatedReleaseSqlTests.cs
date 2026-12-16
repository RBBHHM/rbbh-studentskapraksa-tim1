using System.Text.RegularExpressions;
using IntegrationTests.Tests.Users;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.IoC.Extensions.Health;

namespace IntegrationTests.Tests.Registry;

public sealed class RegistryConsolidatedReleaseSqlTests
{
    [Fact]
    public void RequiredMainBaselineMatchesRegisteredEfMigrations()
    {
        using var legacy = new ConnectedPartiesDbContext(new DbContextOptionsBuilder<ConnectedPartiesDbContext>()
            .UseSqlServer("Server=localhost;Database=MetadataOnly;Integrated Security=true;TrustServerCertificate=true").Options);
        using var stream = typeof(RegistryConsolidatedReleaseSqlTests).Assembly.GetManifestResourceStream("RegistryCompleteCutover.sql")!;
        using var reader = new StreamReader(stream);
        var script = reader.ReadToEnd();
        var baseline = script[script.IndexOf("INSERT @RequiredMain VALUES", StringComparison.Ordinal)..];
        baseline = baseline[..baseline.IndexOf(';')];
        var declared = Regex.Matches(baseline, @"N'([^']+)'").Select(m => m.Groups[1].Value).OrderBy(x => x, StringComparer.Ordinal).ToArray();
        var expected = legacy.Database.GetMigrations()
            .Where(id => string.CompareOrdinal(id, "20261211180000_SeedReportCoverage") <= 0)
            .OrderBy(x => x, StringComparer.Ordinal).ToArray();
        Assert.Equal(expected, declared);
    }

    [SqlServerFact]
    public async Task ConsolidatedReleaseRehearsesCommitsAndRerunsWithEfHistory()
    {
        var connection = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(SqlServerFactAttribute.Variable))
        { InitialCatalog = "RBBH_REGISTRY_RELEASE_" + Guid.NewGuid().ToString("N") };
        var options = new DbContextOptionsBuilder<ConnectedPartiesDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using var legacy = new ConnectedPartiesDbContext(options);
        try
        {
            await legacy.GetService<IMigrator>().MigrateAsync("20261211180000_SeedReportCoverage");
            legacy.RelatedPersons.Add(new RelatedPerson { FirstName = "Release", LastName = "Fixture",
                FBAId = "0000000001", Residency = ResidencyType.NonResident, CreatedBy = "fixture", IsActive = true });
            await legacy.SaveChangesAsync();

            using var stream = typeof(RegistryConsolidatedReleaseSqlTests).Assembly.GetManifestResourceStream("RegistryCompleteCutover.sql")!;
            using var reader = new StreamReader(stream);
            var script = (await reader.ReadToEndAsync())
                .Replace("DECLARE @ExpectedDatabase sysname = N'RelatedPartiesRegDB';", $"DECLARE @ExpectedDatabase sysname = N'{connection.InitialCatalog}';")
                .Replace("DECLARE @WritersStopped bit = 0;", "DECLARE @WritersStopped bit = 1;");
            await using var sql = new SqlConnection(connection.ConnectionString);
            await sql.OpenAsync();

            async Task Run(string body)
            {
                await using var command = sql.CreateCommand();
                command.CommandText = body;
                await command.ExecuteNonQueryAsync();
            }

            await Run(script);
            await using (var check = sql.CreateCommand())
            {
                check.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.INDIVIDUALS',N'U') IS NULL THEN 1 ELSE 0 END";
                Assert.Equal(1, (int)(await check.ExecuteScalarAsync())!);
            }
            Assert.NotEmpty(await legacy.Database.GetPendingMigrationsAsync());

            // Main-only can commit main migrations without creating/freeze-switching registry storage.
            var mainOnly = script.Replace("DECLARE @MainOnly bit = 0;", "DECLARE @MainOnly bit = 1;")
                .Replace("DECLARE @Apply bit = 0;", "DECLARE @Apply bit = 1;");
            await Run(mainOnly);
            Assert.Empty(await legacy.Database.GetPendingMigrationsAsync());
            await using (var check = sql.CreateCommand())
            {
                check.CommandText = "SELECT CASE WHEN OBJECT_ID(N'dbo.INDIVIDUALS',N'U') IS NULL AND OBJECT_ID(N'dbo.__RegistryMigrationHistory',N'U') IS NULL THEN 1 ELSE 0 END";
                Assert.Equal(1, (int)(await check.ExecuteScalarAsync())!);
            }
            var prohibited = script.Replace("DECLARE @Apply bit = 0;", "DECLARE @Apply bit = 1;")
                .Replace("DECLARE @AllowDeferredGraphCheck bit = 0;", "DECLARE @AllowDeferredGraphCheck bit = 1;");
            var error = await Assert.ThrowsAsync<SqlException>(() => Run(prohibited));
            Assert.Equal(51217, error.Number);

            // Simulate the two local historical records observed on an existing database.
            // The release must preserve them without replaying their unavailable source.
            await Run("INSERT dbo.__EFMigrationsHistory (MigrationId, ProductVersion) VALUES (N'20261208121346_SeedUnlockRequestAndRecordStatusCodebooks', N'10.0.3'), (N'20261208151357_ConfigureUnlockRequestAndRecordStatusColumns', N'10.0.3');");
            var apply = script.Replace("DECLARE @Apply bit = 0;", "DECLARE @Apply bit = 1;");
            await Run(apply);
            Assert.Empty(await legacy.Database.GetPendingMigrationsAsync());

            await using var registry = new RegistryMigrationContext(new DbContextOptionsBuilder<RegistryMigrationContext>()
                .UseSqlServer(connection.ConnectionString, server => server.MigrationsHistoryTable(RegistryMigrationContext.HistoryTable, "dbo")).Options);
            Assert.Empty(await registry.Database.GetPendingMigrationsAsync());
            await using var compatible = new RegistryCompatibilityDbContext(options);
            var health = new DatabaseHealthCheck(compatible);
            Assert.Equal(HealthStatus.Healthy, (await health.CheckHealthAsync(new HealthCheckContext())).Status);
            Assert.Equal("Release", (await compatible.RelatedPersons.AsNoTracking().SingleAsync()).FirstName);

            await Run(apply);
            await using (var check = sql.CreateCommand())
            {
                check.CommandText = "SELECT COUNT(*) FROM dbo.__EFMigrationsHistory WHERE MigrationId IN (N'20261208121346_SeedUnlockRequestAndRecordStatusCodebooks', N'20261208151357_ConfigureUnlockRequestAndRecordStatusColumns')";
                Assert.Equal(2, (int)(await check.ExecuteScalarAsync())!);
            }
            Assert.Equal(1, await compatible.RelatedPersons.CountAsync());
            Assert.Equal(HealthStatus.Healthy, (await health.CheckHealthAsync(new HealthCheckContext())).Status);
        }
        finally { await legacy.Database.EnsureDeletedAsync(); }
    }
}
