using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261203153000_SeedFbaReportAlertResources")]
public sealed class SeedFbaReportAlertResources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Reports', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'reports.fba-period-title', N'Izvještajni period za FBA Excel'),
            (N'BS', N'errors.finance.source.not.configured', N'FinRep izvor za FBA Excel nije podešen. Obratite se administratoru aplikacije.'),
            (N'EN', N'reports.fba-period-title', N'Reporting period for the FBA workbook'),
            (N'EN', N'errors.finance.source.not.configured', N'The FinRep source for the FBA workbook is not configured. Contact the application administrator.'),
            (N'DE', N'reports.fba-period-title', N'Berichtszeitraum für die FBA-Excel-Datei'),
            (N'DE', N'errors.finance.source.not.configured', N'Die FinRep-Datenquelle für die FBA-Excel-Datei ist nicht eingerichtet. Wenden Sie sich an die Anwendungsadministration.')
        ) AS seed (LanguageCode, ResourceKey, Label)
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES AS entry
            WHERE entry.DEFINITION_ID = @packs AND entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);

        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve language pack resources, including administrator edits.
    }
}
