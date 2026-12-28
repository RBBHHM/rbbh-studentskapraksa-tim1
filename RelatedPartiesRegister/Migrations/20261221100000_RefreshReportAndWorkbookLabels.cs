using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261221100000_RefreshReportAndWorkbookLabels")]
public sealed class RefreshReportAndWorkbookLabels : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = N'LANGUAGE_PACKS' AND IS_ACTIVE = 1);
        IF @packs IS NULL
            THROW 51011, 'An active LANGUAGE_PACKS definition is required.', 1;
        DECLARE @labels TABLE (LanguageCode nvarchar(10), ResourceKey nvarchar(200), Label nvarchar(4000));
        INSERT @labels VALUES
            (N'BS', N'common.import', N'Uvezi'),
            (N'BS', N'common.export', N'Izvezi'),
            (N'BS', N'import.result-title', N'Rezultat uvoza'),
            (N'BS', N'import.file', N'Datoteka'),
            (N'BS', N'import.empty-file', N'Datoteka je prazna. Koristite propisani predložak.'),
            (N'BS', N'import.invalid-workbook', N'Dokument nije prihvaćen. Provjerite format i ispravnost .xlsx datoteke.'),
            (N'BS', N'reports.fba-type', N'FBA izvještaj'),
            (N'BS', N'reports.fba-error', N'FBA izvještaj nije generisan'),
            (N'BS', N'reports.saved-download-help', N'Automatsko preuzimanje nije uspjelo. Koristite dugme Preuzmi za sačuvani izvještaj.'),
            (N'BS', N'reports.subtitle', N'Generišite i preuzmite dnevne, mjesečne i FBA izvještaje.'),
            (N'BS', N'codes.import', N'Pregled i uvoz'),
            (N'BS', N'codes.preview', N'Potvrditi uvoz?'),
            (N'BS', N'guide.physical.point6', N'Na stranici Fizička lica kliknite Izvezi za pregled zapisa. Uvezi i Preuzmi predložak dostupni su uz dozvolu za unos; u zaključanom periodu uvoz nije dostupan. Nakon uvoza provjerite broj uspješnih i odbijenih redova; brisanje deaktivira zapis.'),
            (N'BS', N'guide.legal.point3', N'Na stranici Pravna lica kliknite Preuzmi predložak, sačuvajte nazive kolona i popunite šifre i DA/NE kroz ponuđene liste. Uz dozvolu za unos kliknite Uvezi; u rezultatu pogledajte broj prihvaćenih redova i greške s brojem reda i kolonom. Izvezi preuzima postojeće zapise.'),
            (N'BS', N'guide.limits.point4', N'Na stranici Limiti kliknite Izvezi; uz dozvolu za unos preuzmite predložak pa koristite Uvezi. Greške provjerite u rezultatu uvoza. Na stranici Kapital Izvezi sadrži tekući i ranije zabilježene periode; brisanje limita je trajno i traži potvrdu.'),
            (N'BS', N'guide.reports.point1', N'Na stranici Izvještaji dostupni su dnevni i interni mjesečni izvještaj po partiji te zaseban mjesečni FBA izvještaj po klijentu.'),
            (N'BS', N'guide.reports.point3', N'Na stranici Izvještaji, uz dozvolu za generisanje, kliknite Generiši dnevni ili odaberite Izvještajni mjesec i kliknite Generiši mjesečni odnosno Generiši FBA izvještaj. Sačekajte potvrdu zapisa u arhivi; generisanje nije moguće bez potrebnog presjeka podataka.'),
            (N'BS', N'reports.generate-fba', N'Generiši FBA izvještaj'),
            (N'BS', N'reports.fba-period-title', N'Izvještajni period za FBA izvještaj'),
            (N'BS', N'reports.fba-configured-periods', N'Dostupni FinRep presjeci za FBA izvještaj (godina-mjesec): {0}.'),
            (N'BS', N'errors.finance.source.not.configured', N'FinRep izvor za FBA izvještaj nije podešen. Obratite se administratoru aplikacije.'),
            (N'BS', N'guide.reports.point7', N'U FBA izvještaju ID / FBA se popunjava za nerezidente. DPD prikazuje broj dana kašnjenja kada izvor ima podatak. Prazan DPD označava da za tog klijenta vrijednost nije dostupna. Lice bez zapisa u dostupnom mjesečnom presjeku prikazuje se s izloženošću 0.'),
            (N'BS', N'guide.physical.point8', N'Na stranici Fizička lica kliknite Preuzmi predložak, ne mijenjajte zaglavlja i popunite šifre i DA/NE pomoću lista. Za člana porodice unesite vezu s povezanim licem. Nakon Uvezi otvorite rezultat i ispravite naznačeni red i kolonu prije ponovnog slanja.'),
            (N'BS', N'errors.workbook.size', N'Datoteka smije imati najviše 10 MB.'),
            (N'BS', N'validation.registry.bank.relation.required', N'Polje ''Povezano lice s Bankom'' je obavezno.'),
            (N'BS', N'workbook.codelist.data.required', N'Datoteka mora sadržavati zaglavlje i najmanje jedan red podataka.'),
            (N'BS', N'workbook.data.empty', N'Datoteka nema nijedan red podataka ispod zaglavlja.'),
            (N'BS', N'workbook.data.limit', N'Datoteka sadrži {0} redova. Dozvoljeno je najviše {1} redova po uvozu.'),
            (N'BS', N'workbook.empty', N'Datoteka je prazna. Koristite propisani predložak sa zaglavljem i podacima.'),
            (N'BS', N'workbook.invalid', N'Datoteka nije ispravna ili je oštećena. Sačuvajte je kao .xlsx i pokušajte ponovo.'),
            (N'BS', N'workbook.schema.count', N'Predložak mora sadržavati tačno {0} kolona, a pronađeno je {1}. Nemojte dodavati, uklanjati niti premještati kolone.'),
            (N'EN', N'common.import', N'Import'),
            (N'EN', N'common.export', N'Export'),
            (N'EN', N'import.result-title', N'Import result'),
            (N'EN', N'import.file', N'file'),
            (N'EN', N'reports.subtitle', N'Generate and download daily, monthly and FBA reports.'),
            (N'EN', N'codes.import', N'Preview and import'),
            (N'EN', N'codes.preview', N'Confirm import?'),
            (N'EN', N'guide.physical.point6', N'On Individuals, click Export to review records. Import and Download template require write permission; import is unavailable in a locked period. After import, check accepted and rejected row counts; deletion deactivates a record.'),
            (N'EN', N'guide.legal.point3', N'On Legal entities, click Download template, keep the column names and select codes and DA/NE from the offered lists. With write permission, click Import; check accepted rows and errors by row number and column in the result. Export downloads existing records.'),
            (N'EN', N'guide.limits.point4', N'On Limits, click Export; with write permission download the template and use Import. Check errors in the import result. On Capital, Export includes current and previously recorded periods; deleting a limit is permanent and requires confirmation.'),
            (N'EN', N'guide.reports.point3', N'On Reports, with generation permission, click Generate daily or select a Reporting month and click Generate monthly or Generate FBA report. Wait for the archive entry; a report cannot be generated without the required data snapshot.'),
            (N'EN', N'reports.generate-fba', N'Generate FBA report'),
            (N'EN', N'guide.physical.point8', N'On Individuals click Download template, keep the headings and select codes and DA/NE from the lists. For a family member enter their link to the related person. After Import, open the result and correct the indicated row and column before trying again.'),
            (N'DE', N'common.import', N'Importieren'),
            (N'DE', N'common.export', N'Exportieren'),
            (N'DE', N'import.result-title', N'Ergebnis des Imports'),
            (N'DE', N'import.file', N'Datei'),
            (N'DE', N'reports.fba-type', N'FBA-Bericht'),
            (N'DE', N'reports.fba-error', N'FBA-Bericht konnte nicht erstellt werden'),
            (N'DE', N'reports.saved-download-help', N'Der automatische Download ist fehlgeschlagen. Wählen Sie Herunterladen, um die gespeicherte Datei abzurufen.'),
            (N'DE', N'reports.subtitle', N'Tages-, Monats- und FBA-Berichte erstellen und herunterladen.'),
            (N'DE', N'codes.import', N'Vorschau und Import'),
            (N'DE', N'codes.preview', N'Import bestätigen?'),
            (N'DE', N'guide.physical.point6', N'Unter Natürliche Personen laden Sie mit Exportieren die Einträge herunter. Importieren und Vorlage herunterladen erfordern Schreibrecht; bei gesperrtem Zeitraum ist der Import nicht verfügbar. Prüfen Sie danach angenommene und abgelehnte Zeilen; Löschen deaktiviert den Eintrag.'),
            (N'DE', N'guide.legal.point3', N'Unter Juristische Personen wählen Sie Vorlage herunterladen, behalten die Spaltennamen bei und wählen Codes sowie DA/NE aus den Listen. Mit Schreibrecht wählen Sie Importieren; prüfen Sie angenommene Zeilen und Fehler mit Zeilen- und Spaltenangabe. Exportieren lädt die Einträge herunter.'),
            (N'DE', N'guide.limits.point4', N'Unter Limite wählen Sie Exportieren; mit Schreibrecht laden Sie die Vorlage herunter und nutzen Importieren. Prüfen Sie Fehler im Importergebnis. Unter Kapital umfasst Exportieren aktuelle und frühere Zeiträume; das Löschen eines Limits ist endgültig und erfordert Bestätigung.'),
            (N'DE', N'guide.reports.point1', N'Unter Berichte finden Sie Tages- und interne Monatsberichte je Konto sowie einen separaten monatlichen FBA-Bericht je Kunde.'),
            (N'DE', N'guide.reports.point3', N'Unter Berichte klicken Sie mit Erstellrecht auf Tagesbericht erstellen oder wählen einen Berichtsmonat und klicken Monatsbericht erstellen bzw. FBA-Bericht erstellen. Warten Sie auf den Archiveintrag; ohne den benötigten Datenstand kann kein Bericht erstellt werden.'),
            (N'DE', N'reports.generate-fba', N'FBA-Bericht erstellen'),
            (N'DE', N'reports.fba-period-title', N'Berichtszeitraum für den FBA-Bericht'),
            (N'DE', N'reports.fba-configured-periods', N'Verfügbare FinRep-Datenstände für den FBA-Bericht (Jahr-Monat): {0}.'),
            (N'DE', N'errors.finance.source.not.configured', N'Die FinRep-Datenquelle für den FBA-Bericht ist nicht eingerichtet. Wenden Sie sich an die Anwendungsadministration.'),
            (N'DE', N'guide.physical.point8', N'Unter Natürliche Personen wählen Sie Vorlage herunterladen, behalten die Spaltennamen bei und wählen Codes und DA/NE aus den Listen. Bei Familienangehörigen geben Sie die Verbindung zur nahestehenden Person ein. Nach Importieren korrigieren Sie im Ergebnis die angegebene Zeile und Spalte und versuchen es erneut.'),
            (N'DE', N'errors.workbook.size', N'Die Datei darf höchstens 10 MB groß sein.'),
            (N'DE', N'workbook.codelist.data.required', N'Die Datei muss eine Kopfzeile und mindestens eine Datenzeile enthalten.'),
            (N'DE', N'workbook.data.empty', N'Die Datei enthält keine Datenzeilen unter der Kopfzeile.'),
            (N'DE', N'workbook.data.limit', N'Die Datei enthält {0} Zeilen. Pro Import sind höchstens {1} Zeilen zulässig.'),
            (N'DE', N'workbook.empty', N'Die Datei ist leer. Verwenden Sie die vorgesehene Vorlage mit Kopfzeile und Daten.'),
            (N'DE', N'workbook.invalid', N'Die Datei ist ungültig oder beschädigt. Speichern Sie sie als .xlsx und versuchen Sie es erneut.'),
            (N'DE', N'workbook.schema.count', N'Die Vorlage muss genau {0} Spalten enthalten; gefunden wurden {1}. Fügen Sie keine Spalten hinzu und entfernen oder verschieben Sie keine.'),
            (N'EN', N'errors.workbook.size', N'The file must not exceed 10 MB.'),
            (N'EN', N'workbook.codelist.data.required', N'The file must contain a header and at least one data row.'),
            (N'EN', N'workbook.data.empty', N'The file has no data rows below the header.'),
            (N'EN', N'workbook.data.limit', N'The file contains {0} rows. At most {1} rows are allowed per import.'),
            (N'EN', N'workbook.empty', N'The file is empty. Use the prescribed template with headers and data.'),
            (N'EN', N'workbook.invalid', N'The file is invalid or damaged. Save it as .xlsx and try again.'),
            (N'EN', N'workbook.schema.count', N'The template must contain exactly {0} columns; {1} were found. Do not add, remove or reorder columns.'),
            (N'BS', N'release.references', N'Korisni linkovi'),
            (N'BS', N'release.repository', N'Repozitorij'),
            (N'BS', N'release.documentation', N'Dokumentacija'),
            (N'EN', N'release.references', N'Useful links'),
            (N'EN', N'release.repository', N'Repository'),
            (N'EN', N'release.documentation', N'Documentation'),
            (N'DE', N'release.references', N'Nützliche Links'),
            (N'DE', N'release.repository', N'Repository'),
            (N'DE', N'release.documentation', N'Dokumentation');
        UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME()
        FROM dbo.CODELIST_VALUES AS entry JOIN @labels AS seed
            ON entry.ID12 COLLATE Latin1_General_100_CI_AS = seed.LanguageCode COLLATE Latin1_General_100_CI_AS
            AND entry.ID13 COLLATE Latin1_General_100_CI_AS = seed.ResourceKey COLLATE Latin1_General_100_CI_AS
        WHERE entry.DEFINITION_ID = @packs AND
            (entry.ID16 IS NULL OR entry.ID16 COLLATE Latin1_General_100_BIN2 <> seed.Label COLLATE Latin1_General_100_BIN2);
        DECLARE @updated int = @@ROWCOUNT;
        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Application', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM @labels AS seed
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES AS entry
            WHERE entry.DEFINITION_ID = @packs AND entry.ID12 COLLATE Latin1_General_100_CI_AS = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 COLLATE Latin1_General_100_CI_AS = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);
        IF @@ROWCOUNT > 0 OR @updated > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
