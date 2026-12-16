using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261129160000_SeedCodebookDeleteMessages")]
public sealed class SeedCodebookDeleteMessages : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;
        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID16, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Codebooks', seed.Label, 'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'codes.delete.active', N'Potvrdom se ova vrijednost deaktivira i trajno briše u jednom koraku.'),
            (N'BS', N'codes.delete.inactive', N'Ova vrijednost je neaktivna. Potvrdom se trajno briše.'),
            (N'BS', N'codes.delete.deactivate', N'Deaktiviraj i obriši'),
            (N'BS', N'codes.delete.progress', N'Brisanje vrijednosti…'),
            (N'BS', N'codes.delete.checking', N'Provjeravamo gdje se vrijednost koristi…'),
            (N'BS', N'codes.delete.blocked', N'Šta trenutno sprečava brisanje'),
            (N'BS', N'codes.delete.record', N'Vrijednost br. {0}'),
            (N'BS', N'codes.delete.open.translations', N'Otvori prijevode ovog jezika'),
            (N'BS', N'codes.delete.translations', N'Jezik ima prijevode u LANGUAGE_PACKS. Prvo obrišite njegove prijevode.'),
            (N'BS', N'codes.delete.default', N'Ovo je zadani jezik aplikacije. Prvo promijenite postavku Localization:DefaultLanguage.'),
            (N'BS', N'codes.delete.default.translation', N'Ovo je prijevod za zadani jezik. Možete ga urediti u LANGUAGE_PACKS.'),
            (N'BS', N'codes.delete.legal', N'Pravna lica koriste ovu vrijednost u polju Osnov povezanosti. Zamijenite je na tim zapisima.'),
            (N'BS', N'codes.delete.individuals', N'Fizička lica koriste ovu vrijednost kao osnov povezanosti ili posebnog odnosa. Zamijenite je na tim zapisima.'),
            (N'BS', N'codes.delete.limits', N'Limiti koriste ovu vrijednost u polju Vrsta limita. Zamijenite je na tim zapisima.'),
            (N'EN', N'codes.delete.active', N'Confirm to deactivate and permanently delete this value in one step.'),
            (N'EN', N'codes.delete.inactive', N'This value is inactive. Confirm to permanently delete it.'),
            (N'EN', N'codes.delete.deactivate', N'Deactivate and delete'),
            (N'EN', N'codes.delete.progress', N'Deleting value…'),
            (N'EN', N'codes.delete.checking', N'Checking where this value is used…'),
            (N'EN', N'codes.delete.blocked', N'What currently blocks deletion'),
            (N'EN', N'codes.delete.record', N'Value no. {0}'),
            (N'EN', N'codes.delete.open.translations', N'Open translations for this language'),
            (N'EN', N'codes.delete.translations', N'This language has translations in LANGUAGE_PACKS. Delete its translations first.'),
            (N'EN', N'codes.delete.default', N'This is the default application language. Change the Localization:DefaultLanguage setting first.'),
            (N'EN', N'codes.delete.default.translation', N'This translation belongs to the default language. You can edit it in LANGUAGE_PACKS.'),
            (N'EN', N'codes.delete.legal', N'Legal entities use this value as a relationship basis. Replace it on those records.'),
            (N'EN', N'codes.delete.individuals', N'Individuals use this value as a relationship or special relationship basis. Replace it on those records.'),
            (N'EN', N'codes.delete.limits', N'Limits use this value in the Limit type field. Replace it on those records.'),
            (N'DE', N'codes.delete.active', N'Mit der Bestätigung wird dieser Wert in einem Schritt deaktiviert und dauerhaft gelöscht.'),
            (N'DE', N'codes.delete.inactive', N'Dieser Wert ist inaktiv. Bestätigen Sie, um ihn dauerhaft zu löschen.'),
            (N'DE', N'codes.delete.deactivate', N'Deaktivieren und löschen'),
            (N'DE', N'codes.delete.progress', N'Wert wird gelöscht…'),
            (N'DE', N'codes.delete.checking', N'Die Verwendung dieses Werts wird geprüft…'),
            (N'DE', N'codes.delete.blocked', N'Was das Löschen derzeit verhindert'),
            (N'DE', N'codes.delete.record', N'Wert Nr. {0}'),
            (N'DE', N'codes.delete.open.translations', N'Übersetzungen für diese Sprache öffnen'),
            (N'DE', N'codes.delete.translations', N'Für diese Sprache gibt es Übersetzungen in LANGUAGE_PACKS. Löschen Sie zuerst ihre Übersetzungen.'),
            (N'DE', N'codes.delete.default', N'Dies ist die Standardsprache der Anwendung. Ändern Sie zuerst die Einstellung Localization:DefaultLanguage.'),
            (N'DE', N'codes.delete.default.translation', N'Diese Übersetzung gehört zur Standardsprache. Sie können sie in LANGUAGE_PACKS bearbeiten.'),
            (N'DE', N'codes.delete.legal', N'Juristische Personen verwenden diesen Wert als Beziehungsgrundlage. Ersetzen Sie ihn in diesen Datensätzen.'),
            (N'DE', N'codes.delete.individuals', N'Natürliche Personen verwenden diesen Wert als Grundlage einer Beziehung oder Sonderbeziehung. Ersetzen Sie ihn in diesen Datensätzen.'),
            (N'DE', N'codes.delete.limits', N'Limits verwenden diesen Wert im Feld Limittyp. Ersetzen Sie ihn in diesen Datensätzen.')
        ) AS seed(LanguageCode, ResourceKey, Label)
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES AS entry WHERE entry.DEFINITION_ID = @packs
                AND entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS
                AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);
        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
