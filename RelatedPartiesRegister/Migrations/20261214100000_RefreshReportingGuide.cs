using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261214100000_RefreshReportingGuide")]
public sealed class RefreshReportingGuide : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME()
        FROM dbo.CODELIST_VALUES AS entry
        JOIN (VALUES
            (N'BS', N'guide.reports.point7', N'U FBA Excelu ID / FBA se popunjava za nerezidente. DPD prikazuje broj dana kašnjenja kada izvor ima podatak. Prazan DPD označava da za tog klijenta vrijednost nije dostupna. Lice bez zapisa u dostupnom mjesečnom presjeku prikazuje se s izloženošću 0.'),
            (N'BS', N'guide.reports.point8', N'U arhivi na stranici Izvještaji provjerite datum i izvor, pa kliknite Preuzmi za sačuvani dnevni, interni mjesečni ili FBA izvještaj. Ako preuzimanje odmah nakon generisanja ne uspije, koristite isti zapis iz arhive.'),
            (N'EN', N'guide.reports.point7', N'In the FBA workbook, ID / FBA is populated for non-residents. DPD shows days past due when the source provides a value. A blank DPD means no value is available for that client. A person with no record in the available monthly snapshot is included with zero exposure.'),
            (N'EN', N'guide.reports.point8', N'In the Reports archive check the date and source, then click Download for a saved daily, internal monthly or FBA report. If the immediate download after generation fails, use the same archive entry.'),
            (N'DE', N'guide.reports.point7', N'In der FBA-Datei wird ID / FBA für Gebietsfremde ausgefüllt. DPD zeigt die überfälligen Tage an, sofern die Quelle einen Wert liefert. Ein leeres DPD-Feld bedeutet, dass für diesen Kunden kein Wert verfügbar ist. Eine Person ohne Eintrag im verfügbaren Monatsbestand wird mit einem Risikobetrag von 0 ausgewiesen.'),
            (N'DE', N'guide.reports.point8', N'Prüfen Sie unter Berichte im Archiv Datum und Datenquelle und klicken Sie Herunterladen für den gespeicherten Tages-, internen Monats- oder FBA-Bericht. Schlägt der sofortige Download fehl, verwenden Sie denselben Archiveintrag.')
        ) AS seed (LanguageCode, ResourceKey, Label)
          ON entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS
        WHERE entry.DEFINITION_ID = @packs;

        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
