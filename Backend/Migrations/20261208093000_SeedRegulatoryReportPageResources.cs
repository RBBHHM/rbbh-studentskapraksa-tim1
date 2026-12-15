using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261208093000_SeedRegulatoryReportPageResources")]
public sealed class SeedRegulatoryReportPageResources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Reports', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'reports.period', N'Izvještajni mjesec'),
            (N'BS', N'reports.archive', N'Arhiva izvještaja'),
            (N'BS', N'reports.client-exports', N'Izvoz podataka o klijentima'),
            (N'BS', N'reports.fba-type', N'FBA Excel'),
            (N'BS', N'reports.periods-unavailable', N'Nema dostupnih mjesečnih presjeka'),
            (N'BS', N'reports.periods-empty', N'FinRep još nema dostupan presjek za završen mjesec. Provjerite ponovo nakon zatvaranja mjeseca.'),
            (N'BS', N'reports.periods-load-error', N'Dostupne mjesece trenutno nije moguće učitati. Pokušajte ponovo. Ako se poruka ponovi, javite se podršci.'),
            (N'BS', N'reports.source-disabled', N'Finansijski izvor za ovaj izvještaj nije uključen ili podešen. Obratite se administratoru aplikacije.'),
            (N'BS', N'reports.period-missing', N'FinRep presjek za odabrani mjesec više nije dostupan. Osvježite listu perioda i odaberite dostupan mjesec.'),
            (N'BS', N'reports.finance-unreachable', N'Bankovni izvor trenutno nije moguće pročitati. Pokušajte ponovo. Ako se poruka ponovi, javite se podršci.'),
            (N'BS', N'reports.finance-incomplete', N'Za ovaj period nedostaje finansijski presjek ili dio obaveznih podataka. Izvještaj nije sačuvan.'),
            (N'BS', N'reports.reconciliation-required', N'Presjek ili podaci registra zahtijevaju usklađivanje. Obratite se podršci i navedite vrstu izvještaja i period.'),
            (N'BS', N'reports.no-eligible-clients', N'Za ovaj period nema aktivnih, verifikovanih lica koja ulaze u izvještaj.'),
            (N'BS', N'reports.daily-error', N'Dnevni izvještaj nije generisan'),
            (N'BS', N'reports.monthly-error', N'Mjesečni izvještaj nije generisan'),
            (N'BS', N'reports.fba-error', N'FBA Excel nije generisan'),
            (N'BS', N'reports.download-error', N'Preuzimanje nije uspjelo'),
            (N'BS', N'reports.saved', N'Izvještaj je sačuvan'),
            (N'BS', N'reports.saved-summary', N'{0} · {1} · Broj klijenata: {2}'),
            (N'BS', N'reports.saved-download-help', N'Automatsko preuzimanje nije uspjelo. Koristite dugme Preuzmi za sačuvani Excel.'),
            (N'BS', N'errors.report.no.eligible.clients', N'Za ovaj period nema aktivnih, verifikovanih lica koja ulaze u izvještaj.'),
            (N'EN', N'reports.period', N'Reporting month'),
            (N'EN', N'reports.archive', N'Report archive'),
            (N'EN', N'reports.client-exports', N'Client data exports'),
            (N'EN', N'reports.fba-type', N'FBA workbook'),
            (N'EN', N'reports.periods-unavailable', N'No monthly snapshots available'),
            (N'EN', N'reports.periods-empty', N'FinRep has no available snapshot for a completed month yet. Check again after month-end close.'),
            (N'EN', N'reports.periods-load-error', N'Available months could not be loaded. Try again or contact support if the issue persists.'),
            (N'EN', N'reports.source-disabled', N'The financial source for this report is disabled or missing configuration. Contact the application administrator.'),
            (N'EN', N'reports.period-missing', N'The selected FinRep snapshot is no longer available. Refresh the period list and choose an available month.'),
            (N'EN', N'reports.finance-unreachable', N'The bank source could not be read. Try again or contact support if the issue persists.'),
            (N'EN', N'reports.finance-incomplete', N'The financial snapshot or some required data is missing for this period. The report was not saved.'),
            (N'EN', N'reports.reconciliation-required', N'The snapshot or register data needs reconciliation. Contact support with the report type and period.'),
            (N'EN', N'reports.no-eligible-clients', N'There are no active, verified parties eligible for this report period.'),
            (N'EN', N'reports.daily-error', N'Daily report could not be generated'),
            (N'EN', N'reports.monthly-error', N'Monthly report could not be generated'),
            (N'EN', N'reports.fba-error', N'FBA workbook could not be generated'),
            (N'EN', N'reports.download-error', N'Download failed'),
            (N'EN', N'reports.saved', N'Report saved'),
            (N'EN', N'reports.saved-summary', N'{0} · {1} · Clients: {2}'),
            (N'EN', N'reports.saved-download-help', N'The automatic download failed. Select Download to retrieve the saved workbook.'),
            (N'EN', N'errors.report.no.eligible.clients', N'There are no active, verified parties eligible for this report period.'),
            (N'DE', N'reports.period', N'Berichtsmonat'),
            (N'DE', N'reports.archive', N'Berichtsarchiv'),
            (N'DE', N'reports.client-exports', N'Kundendaten exportieren'),
            (N'DE', N'reports.fba-type', N'FBA-Excel'),
            (N'DE', N'reports.periods-unavailable', N'Keine Monatsdaten verfügbar'),
            (N'DE', N'reports.periods-empty', N'Für einen abgeschlossenen Monat ist noch kein FinRep-Datenstand verfügbar. Prüfen Sie die Liste nach dem Monatsabschluss erneut.'),
            (N'DE', N'reports.periods-load-error', N'Die verfügbaren Monate konnten nicht geladen werden. Versuchen Sie es erneut oder wenden Sie sich an den Support.'),
            (N'DE', N'reports.source-disabled', N'Die Finanzdatenquelle für diesen Bericht ist deaktiviert oder nicht eingerichtet. Wenden Sie sich an die Anwendungsadministration.'),
            (N'DE', N'reports.period-missing', N'Der gewählte FinRep-Datenstand ist nicht mehr verfügbar. Aktualisieren Sie die Liste und wählen Sie einen verfügbaren Monat.'),
            (N'DE', N'reports.finance-unreachable', N'Die Bankdatenquelle konnte nicht gelesen werden. Versuchen Sie es erneut oder wenden Sie sich an den Support.'),
            (N'DE', N'reports.finance-incomplete', N'Für diesen Zeitraum fehlen der Finanzdatenstand oder Pflichtdaten. Der Bericht wurde nicht gespeichert.'),
            (N'DE', N'reports.reconciliation-required', N'Der Datenstand oder die Registerdaten müssen abgestimmt werden. Nennen Sie dem Support die Berichtsart und den Zeitraum.'),
            (N'DE', N'reports.no-eligible-clients', N'Für diesen Zeitraum gibt es keine aktiven, verifizierten Personen, die in den Bericht aufgenommen werden können.'),
            (N'DE', N'reports.daily-error', N'Tagesbericht konnte nicht erstellt werden'),
            (N'DE', N'reports.monthly-error', N'Monatsbericht konnte nicht erstellt werden'),
            (N'DE', N'reports.fba-error', N'FBA-Excel konnte nicht erstellt werden'),
            (N'DE', N'reports.download-error', N'Download fehlgeschlagen'),
            (N'DE', N'reports.saved', N'Bericht gespeichert'),
            (N'DE', N'reports.saved-summary', N'{0} · {1} · Kunden: {2}'),
            (N'DE', N'reports.saved-download-help', N'Der automatische Download ist fehlgeschlagen. Wählen Sie Herunterladen, um die gespeicherte Excel-Datei abzurufen.'),
            (N'DE', N'errors.report.no.eligible.clients', N'Für diesen Zeitraum gibt es keine aktiven, verifizierten Personen, die in den Bericht aufgenommen werden können.')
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
