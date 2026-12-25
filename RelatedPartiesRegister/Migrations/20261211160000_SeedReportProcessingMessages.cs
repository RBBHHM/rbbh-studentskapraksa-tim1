using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261211160000_SeedReportProcessingMessages")]
public sealed class SeedReportProcessingMessages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Reports', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'reports.calendar-closed', N'Danas prema kalendaru Banke nije predviđena dnevna obrada. Izvještaj nije sačuvan.'),
            (N'BS', N'reports.finance-timeout', N'Isteklo je vrijeme za čitanje finansijskih podataka. Izvještaj nije sačuvan. Podršci navedite period i vrijeme pokušaja.'),
            (N'EN', N'reports.calendar-closed', N'The bank calendar has no daily run scheduled today. No report was saved.'),
            (N'EN', N'reports.finance-timeout', N'Reading financial data timed out. No report was saved. Give support the reporting period and the time of your attempt.'),
            (N'DE', N'reports.calendar-closed', N'Laut Bankkalender ist für heute keine Tagesverarbeitung vorgesehen. Es wurde kein Bericht gespeichert.'),
            (N'DE', N'reports.finance-timeout', N'Zeitüberschreitung beim Lesen der Finanzdaten. Es wurde kein Bericht gespeichert. Bitte melden Sie dem Support den Berichtszeitraum und die Uhrzeit des Versuchs.')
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
