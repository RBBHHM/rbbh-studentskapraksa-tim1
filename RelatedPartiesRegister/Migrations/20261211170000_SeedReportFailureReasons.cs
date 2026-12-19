using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261211170000_SeedReportFailureReasons")]
public sealed class SeedReportFailureReasons : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Reports', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'errors.finance.missing.party', N'U bilansu nedostaje broj partije. Finansije trebaju provjeriti polje Partija za odabrani period.'),
            (N'BS', N'errors.finance.missing.amount', N'Za najmanje jednu stavku nedostaje iznos ili ga nije moguće pročitati. Provjerite saldo u izvoru.'),
            (N'BS', N'errors.finance.missing.classification', N'Za vanbilansnu stavku nedostaje oznaka FBA_BS. Bez nje nije moguće provjeriti izuzeće 720.'),
            (N'BS', N'errors.finance.missing.clients', N'Za najmanje jedno lice iz registra nema odgovarajućeg zapisa u bilansu za odabrani mjesec. Provjerite matični broj ili JMBG i datum presjeka.'),
            (N'BS', N'errors.finance.missing.dpd', N'Za posljednji dan odabranog mjeseca nema presjeka dana kašnjenja. Provjerite izvor KasnjenjaPL_Dnevna.'),
            (N'BS', N'errors.finance.daily.snapshot', N'Dnevni bilans ne sadrži podatke za traženi izvještajni dan.'),
            (N'BS', N'errors.finance.overlap', N'Iznos za šifru 1120101 ili 1120103 pripada dvjema grupama. Obračun je zaustavljen dok Finansije ne isprave šifrarnik.'),
            (N'BS', N'errors.finance.filter.mapping', N'Provjerite FINREP šifrarnik za Related Parties Register. Filteri se ne mogu povezati s kolonama izvještaja.'),
            (N'BS', N'errors.finance.account.mapping', N'Konto se ne može jednoznačno povezati s FINREP šifrom. Provjerite kontni plan.'),
            (N'BS', N'errors.finance.no.balances', N'Za odabrani datum nijedna stavka bilansa ne odgovara licima u registru i filterima izvještaja.'),
            (N'BS', N'errors.finance.invalid.keys', N'U registru nedostaje matični broj ili JMBG, format nije ispravan ili se isti broj ponavlja.'),
            (N'BS', N'errors.finance.fba.identifiers', N'Provjerite identifikatore u registru. Za FBA izvještaj nedostaje obavezni identifikator ili ključ klijenta nije ispravan ili jedinstven.'),
            (N'EN', N'errors.finance.missing.party', N'A balance row has no account number. Ask Finance to check Partija for this period.'),
            (N'EN', N'errors.finance.missing.amount', N'An amount is missing or unreadable. Check the source balances.'),
            (N'EN', N'errors.finance.missing.classification', N'An off-balance entry lacks FBA_BS. The 720 exclusion cannot be verified.'),
            (N'EN', N'errors.finance.missing.clients', N'At least one registered party has no balance record for this month. Check the client identifiers and snapshot date.'),
            (N'EN', N'errors.finance.missing.dpd', N'No arrears snapshot exists for the last day of this month. Check KasnjenjaPL_Dnevna.'),
            (N'EN', N'errors.finance.daily.snapshot', N'The daily balance does not contain the requested reporting date.'),
            (N'EN', N'errors.finance.overlap', N'An amount for 1120101 or 1120103 maps to two groups. Calculation stopped pending correction by Finance.'),
            (N'EN', N'errors.finance.filter.mapping', N'Check the Related Parties Register filters in FinRep. They cannot be mapped to the report columns.'),
            (N'EN', N'errors.finance.account.mapping', N'An account cannot be mapped to a unique FinRep code. Check the chart of accounts.'),
            (N'EN', N'errors.finance.no.balances', N'No balance rows match the registry and report filters on this date.'),
            (N'EN', N'errors.finance.invalid.keys', N'A registry identifier is missing, invalid or duplicated.'),
            (N'EN', N'errors.finance.fba.identifiers', N'Check the registry identifiers. A required FBA identifier is missing or the client key is invalid or duplicated.'),
            (N'DE', N'errors.finance.missing.party', N'In der Bilanz fehlt eine Kontonummer. Bitte lassen Sie das Feld Partija für diesen Zeitraum prüfen.'),
            (N'DE', N'errors.finance.missing.amount', N'Ein Betrag fehlt oder ist nicht lesbar. Bitte prüfen Sie die Salden.'),
            (N'DE', N'errors.finance.missing.classification', N'Bei einer außerbilanziellen Position fehlt FBA_BS. Der Ausschluss 720 kann nicht geprüft werden.'),
            (N'DE', N'errors.finance.missing.clients', N'Für mindestens eine registrierte Person fehlt ein Bilanzdatensatz für diesen Monat. Bitte Kennungen und Stichtag prüfen.'),
            (N'DE', N'errors.finance.missing.dpd', N'Für den Monatsultimo fehlt der Zahlungsverzugsdatenbestand. Bitte KasnjenjaPL_Dnevna prüfen.'),
            (N'DE', N'errors.finance.daily.snapshot', N'Die Tagesbilanz enthält den angeforderten Stichtag nicht.'),
            (N'DE', N'errors.finance.overlap', N'Ein Betrag für 1120101 oder 1120103 ist zwei Gruppen zugeordnet. Die Berechnung wurde bis zur Korrektur gestoppt.'),
            (N'DE', N'errors.finance.filter.mapping', N'Bitte die FinRep-Filter für Related Parties Register prüfen. Die Zuordnung zu den Berichtsspalten ist fehlgeschlagen.'),
            (N'DE', N'errors.finance.account.mapping', N'Ein Konto ist keinem eindeutigen FinRep-Code zugeordnet. Bitte den Kontenplan prüfen.'),
            (N'DE', N'errors.finance.no.balances', N'Für diesen Stichtag entsprechen keine Bilanzpositionen dem Register und den Berichtsfiltern.'),
            (N'DE', N'errors.finance.invalid.keys', N'Eine Registerkennung fehlt, ist ungültig oder doppelt vorhanden.'),
            (N'DE', N'errors.finance.fba.identifiers', N'Bitte Registerkennungen prüfen. Eine Pflichtangabe fehlt oder die Kundenkennung ist ungültig oder doppelt vorhanden.')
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
