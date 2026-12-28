using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261209220000_RefreshGuideLanguagePackVersion")]
public sealed class RefreshGuideLanguagePackVersion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        UPDATE dbo.CODELIST_DEFINITIONS
        SET MODIFIED_AT = SYSUTCDATETIME()
        WHERE NAME = N'LANGUAGE_PACKS';
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Keep the updated version; reverting it would allow stale cached resources.
    }
}
