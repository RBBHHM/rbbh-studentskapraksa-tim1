using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261203160000_UpdateFinRepArchiveLabels")]
public sealed class UpdateFinRepArchiveLabels : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME(), MODIFIED_BY = N'migration'
        FROM dbo.CODELIST_VALUES AS entry
        JOIN (VALUES
            (N'BS', N'errors.finance.period.not.configured', N'Za odabrani mjesec nije podešen FinRep presjek.', N'FinRep presjek nije dostupan za odabrani mjesec.'),
            (N'BS', N'reports.fba-configured-periods', N'Mjeseci podešeni za FBA Excel (godina-mjesec): {0}.', N'Dostupni FinRep presjeci za FBA Excel (godina-mjesec): {0}.'),
            (N'EN', N'errors.finance.period.not.configured', N'No FinRep snapshot is configured for the selected month.', N'No FinRep snapshot is available for the selected month.'),
            (N'EN', N'reports.fba-configured-periods', N'Months configured for the FBA workbook (year-month): {0}.', N'Available FinRep snapshots for the FBA workbook (year-month): {0}.'),
            (N'DE', N'errors.finance.period.not.configured', N'Für den ausgewählten Monat ist kein FinRep-Datenstand eingerichtet.', N'Für den ausgewählten Monat ist kein FinRep-Datenstand verfügbar.'),
            (N'DE', N'reports.fba-configured-periods', N'Für die FBA-Excel-Datei eingerichtete Monate (Jahr-Monat): {0}.', N'Verfügbare FinRep-Datenstände für die FBA-Excel-Datei (Jahr-Monat): {0}.')
        ) AS seed (LanguageCode, ResourceKey, PreviousLabel, Label)
            ON entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS
        WHERE entry.DEFINITION_ID = @packs AND entry.ID16 = seed.PreviousLabel;

        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve language pack resources, including administrator edits.
    }
}
