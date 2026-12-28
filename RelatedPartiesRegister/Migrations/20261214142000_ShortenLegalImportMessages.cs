using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261214142000_ShortenLegalImportMessages")]
public sealed class ShortenLegalImportMessages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = N'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        DECLARE @labels TABLE (LanguageCode nvarchar(10), ResourceKey nvarchar(200), PreviousLabel nvarchar(4000), Label nvarchar(4000));
        INSERT @labels VALUES
            (N'BS', N'validation.registry.fba.resident.forbidden', N'Za rezidentno pravno lice ostavite FBA ID prazan. FBA ID se unosi za nerezidenta.', N'Ostavite prazno za rezidenta.'),
            (N'BS', N'validation.tax.format', N'Porezni broj mora imati 13 cifara. Unesite sve cifre bez razmaka.', N'Unesite 13 cifara.'),
            (N'BS', N'validation.tax.checksum', N'Kontrolna cifra poreznog broja nije ispravna. Provjerite broj u evidenciji.', N'Neispravna kontrolna cifra.'),
            (N'BS', N'import.row-error', N'Red {0}: podaci nisu prihvaćeni. Provjerite identifikaciju, obavezna polja i datume.', N'Red {0}: neispravni podaci.'),
            (N'EN', N'validation.registry.fba.resident.forbidden', N'Leave FBA ID blank for a resident legal entity. FBA ID is entered for a non-resident.', N'Leave blank for a resident.'),
            (N'EN', N'validation.tax.format', N'The tax number must contain 13 digits. Enter all digits without spaces.', N'Enter 13 digits.'),
            (N'EN', N'validation.tax.checksum', N'The tax number check digit is invalid. Check the number against the registry.', N'Invalid check digit.'),
            (N'EN', N'import.row-error', N'Row {0}: data was rejected. Check identity, required fields and dates.', N'Row {0}: invalid data.'),
            (N'DE', N'validation.registry.fba.resident.forbidden', N'Lassen Sie die FBA-ID für ein ansässiges Unternehmen leer. Sie wird für nicht ansässige Unternehmen erfasst.', N'Für Gebietsansässige leer lassen.'),
            (N'DE', N'validation.tax.format', N'Die Steuernummer muss aus 13 Ziffern bestehen. Geben Sie alle Ziffern ohne Leerzeichen ein.', N'13 Ziffern eingeben.'),
            (N'DE', N'validation.tax.checksum', N'Die Prüfziffer der Steuernummer ist ungültig. Prüfen Sie die Nummer im Register.', N'Ungültige Prüfziffer.'),
            (N'DE', N'import.row-error', N'Zeile {0}: Daten abgelehnt. Überprüfen Sie Identität, Pflichtfelder und Datumsangaben.', N'Zeile {0}: ungültige Daten.');

        UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME()
        FROM dbo.CODELIST_VALUES AS entry
        JOIN @labels AS seed ON entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS
        WHERE entry.DEFINITION_ID = @packs
            AND (entry.ID16 = seed.PreviousLabel OR entry.ID16 = seed.ResourceKey OR NULLIF(LTRIM(RTRIM(entry.ID16)), N'') IS NULL);

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Legal import', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM @labels AS seed
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES WHERE DEFINITION_ID = @packs
                AND ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);

        UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
