using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations.Registry;

[DbContext(typeof(RegistryMigrationContext))]
[Migration("20261215160000_AddRegistrySchema")]
public sealed class AddRegistrySchema : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider != "Microsoft.EntityFrameworkCore.SqlServer")
            throw new NotSupportedException("Registry schema migration requires SQL Server.");
        using var stream = typeof(AddRegistrySchema).Assembly.GetManifestResourceStream("RegistryAdditive20261215.sql")
            ?? throw new InvalidOperationException("Registry migration resource is missing.");
        using var reader = new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd(), suppressTransaction: false);
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        RegistryMigrationContextModelSnapshot.BuildBaseline(modelBuilder);

    // A downgrade after writes would destroy registry data and historical mappings.
    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Use the coordinated backup/restore and reconciliation procedure.");
}
