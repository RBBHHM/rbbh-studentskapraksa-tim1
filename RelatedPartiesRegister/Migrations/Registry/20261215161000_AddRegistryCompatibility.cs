using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations.Registry;

[DbContext(typeof(RegistryMigrationContext))]
[Migration("20261215161000_AddRegistryCompatibility")]
public sealed class AddRegistryCompatibility : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider != "Microsoft.EntityFrameworkCore.SqlServer")
            throw new NotSupportedException("Registry storage requires SQL Server.");
        using var stream = typeof(AddRegistryCompatibility).Assembly.GetManifestResourceStream("RegistryCompatibility20261215.sql")
            ?? throw new InvalidOperationException("Registry compatibility resource is missing.");
        using var reader = new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd(), suppressTransaction: false);
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        RegistryMigrationContextModelSnapshot.BuildBaseline(modelBuilder);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Use the coordinated backup/restore and reconciliation procedure.");
}
