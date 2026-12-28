using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261203154500_SeedConfiguredFbaPeriodResources")]
public sealed class SeedConfiguredFbaPeriodResources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Reports', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'errors.finance.period.not.configured', N'Za odabrani mjesec nije podešen FinRep presjek.'),
            (N'BS', N'reports.fba-configured-periods', N'Mjeseci podešeni za FBA Excel (godina-mjesec): {0}.'),
            (N'EN', N'errors.finance.period.not.configured', N'No FinRep snapshot is configured for the selected month.'),
            (N'EN', N'reports.fba-configured-periods', N'Months configured for the FBA workbook (year-month): {0}.'),
            (N'DE', N'errors.finance.period.not.configured', N'Für den ausgewählten Monat ist kein FinRep-Datenstand eingerichtet.'),
            (N'DE', N'reports.fba-configured-periods', N'Für die FBA-Excel-Datei eingerichtete Monate (Jahr-Monat): {0}.')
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
