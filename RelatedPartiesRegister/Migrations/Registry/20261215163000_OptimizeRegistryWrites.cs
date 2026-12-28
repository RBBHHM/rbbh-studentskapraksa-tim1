using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations.Registry;

[DbContext(typeof(RegistryMigrationContext))]
[Migration("20261215163000_OptimizeRegistryWrites")]
public sealed class OptimizeRegistryWrites : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        if (ActiveProvider != "Microsoft.EntityFrameworkCore.SqlServer")
            throw new NotSupportedException("Registry storage requires SQL Server.");
        using var stream = typeof(OptimizeRegistryWrites).Assembly.GetManifestResourceStream("RegistryWriteOptimization20261215.sql")
            ?? throw new InvalidOperationException("Registry write optimization resource is missing.");
        using var reader = new StreamReader(stream);
        migrationBuilder.Sql(reader.ReadToEnd(), suppressTransaction: false);
    }

    protected override void BuildTargetModel(ModelBuilder modelBuilder) =>
        RegistryMigrationContextModelSnapshot.BuildBaseline(modelBuilder);

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("Use the coordinated backup/restore and reconciliation procedure.");
}
