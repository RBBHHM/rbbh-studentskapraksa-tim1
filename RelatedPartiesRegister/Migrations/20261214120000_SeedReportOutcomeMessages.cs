using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261214120000_SeedReportOutcomeMessages")]
public sealed class SeedReportOutcomeMessages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = N'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        DECLARE @labels TABLE (LanguageCode nvarchar(10), ResourceKey nvarchar(200), Label nvarchar(4000));
        INSERT @labels VALUES
            (N'BS', N'reports.generation-unconfirmed', N'Ishod generisanja nije potvrđen'),
            (N'BS', N'reports.wait-timeout', N'Isteklo je čekanje na odgovor. Osvježite arhivu prije novog generisanja jer je izvještaj možda sačuvan.'),
            (N'BS', N'reports.refresh-archive', N'Osvježi arhivu'),
            (N'BS', N'reports.failure-reference', N'Referenca za podršku {0}'),
            (N'BS', N'reports.calendar-closed', N'Danas prema kalendaru Banke nije predviđena dnevna obrada. Izvještaj nije sačuvan.'),
            (N'EN', N'reports.generation-unconfirmed', N'Report generation outcome is unconfirmed'),
            (N'EN', N'reports.wait-timeout', N'The request timed out. Refresh the archive before generating again because the report may have been saved.'),
            (N'EN', N'reports.refresh-archive', N'Refresh archive'),
            (N'EN', N'reports.failure-reference', N'Support reference {0}'),
            (N'EN', N'reports.calendar-closed', N'The bank calendar has no daily run scheduled today. No report was saved.'),
            (N'DE', N'reports.generation-unconfirmed', N'Ergebnis der Berichtserstellung unbestätigt'),
            (N'DE', N'reports.wait-timeout', N'Die Wartezeit ist abgelaufen. Aktualisieren Sie das Archiv vor einem neuen Versuch, da der Bericht möglicherweise gespeichert wurde.'),
            (N'DE', N'reports.refresh-archive', N'Archiv aktualisieren'),
            (N'DE', N'reports.failure-reference', N'Supportreferenz {0}'),
            (N'DE', N'reports.calendar-closed', N'Laut Bankkalender ist für heute keine Tagesverarbeitung vorgesehen. Es wurde kein Bericht gespeichert.');

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Reports', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM @labels AS seed
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES AS entry WHERE entry.DEFINITION_ID = @packs
                AND entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);

        UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME()
        FROM dbo.CODELIST_VALUES AS entry
        JOIN @labels AS seed ON entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS
        WHERE entry.DEFINITION_ID = @packs AND (NULLIF(LTRIM(RTRIM(entry.ID16)), N'') IS NULL OR entry.ID16 = seed.ResourceKey);

        UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
