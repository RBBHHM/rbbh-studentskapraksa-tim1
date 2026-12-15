using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261214145000_LocalizeLegalEntityHardDelete")]
public sealed class LocalizeLegalEntityHardDelete : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (
            SELECT ID FROM dbo.CODELIST_DEFINITIONS WITH (UPDLOCK, HOLDLOCK)
            WHERE NAME = N'LANGUAGE_PACKS'
        );
        IF @packs IS NULL
            THROW 50001, N'LANGUAGE_PACKS must exist before this update.', 1;

        DECLARE @labels TABLE (
            LanguageCode nvarchar(10), ResourceKey nvarchar(200), PreviousLabel nvarchar(4000), Label nvarchar(4000)
        );
        INSERT @labels VALUES
            (N'BS', N'errors.registry.legal.delete.in.use', NULL, N'Pravno lice ima povezane limite. Prvo ih uklonite ili povežite s drugim licem.'),
            (N'BS', N'errors.registry.legal.not.found', NULL, N'Pravno lice nije pronađeno.'),
            (N'BS', N'messages.registry.legal.deleted', NULL, N'Pravno lice je trajno obrisano.'),
            (N'BS', N'legal.delete-description', N'Ova radnja može uticati na povezane podatke i ne može se jednostavno poništiti.', N'Pravno lice će biti trajno obrisano iz registra. Brisanje se ne može poništiti.'),
            (N'EN', N'errors.registry.legal.delete.in.use', NULL, N'This legal entity has linked limits. Remove them or link them to another entity first.'),
            (N'EN', N'errors.registry.legal.not.found', NULL, N'The legal entity was not found.'),
            (N'EN', N'messages.registry.legal.deleted', NULL, N'The legal entity was permanently deleted.'),
            (N'EN', N'legal.delete-description', N'This action may affect related data and cannot be easily undone.', N'This legal entity will be permanently deleted from the register. This action cannot be undone.'),
            (N'DE', N'errors.registry.legal.delete.in.use', NULL, N'Dieser juristischen Person sind Limite zugeordnet. Entfernen Sie sie zuerst oder ordnen Sie sie einer anderen Person zu.'),
            (N'DE', N'errors.registry.legal.not.found', NULL, N'Die juristische Person wurde nicht gefunden.'),
            (N'DE', N'messages.registry.legal.deleted', NULL, N'Die juristische Person wurde endgültig gelöscht.'),
            (N'DE', N'legal.delete-description', N'Diese Aktion kann verknüpfte Daten betreffen und lässt sich möglicherweise nicht einfach rückgängig machen.', N'Die juristische Person wird endgültig aus dem Register gelöscht. Dieser Vorgang kann nicht rückgängig gemacht werden.'),
            (N'BS', N'guide.legal.point2', N'Na stranici Pravna lica uz dozvolu za unos i otvoren period kliknite Novi zapis, popunite obavezna polja i Sačuvaj. Olovka uređuje postojeći zapis; potvrda ga verificira, a brisanje deaktivira. Rezultat provjerite u osvježenoj tabeli i statusu.', N'Na stranici Pravna lica uz dozvolu za unos i otvoren period kliknite Novi zapis, popunite obavezna polja i Sačuvaj. Olovka uređuje postojeći zapis; potvrda ga verificira, a brisanje trajno uklanja pravno lice ako nema povezanih limita. Rezultat provjerite u osvježenoj tabeli i statusu.'),
            (N'EN', N'guide.legal.point2', N'On Legal entities, with write permission and an open period, click New record, fill in required fields and Save. The pencil edits an existing record, confirm verifies it, and delete deactivates it. Check the refreshed table and status.', N'On Legal entities, with write permission and an open period, click New record, fill in required fields and Save. The pencil edits an existing record, confirm verifies it, and delete permanently removes the legal entity if it has no linked limits. Check the refreshed table and status.'),
            (N'DE', N'guide.legal.point2', N'Unter Juristische Personen klicken Sie mit Schreibrecht und bei offenem Zeitraum auf Neuer Eintrag, erfassen die Pflichtfelder und wählen Speichern. Der Stift bearbeitet den Eintrag, Bestätigen verifiziert ihn, Löschen deaktiviert ihn. Prüfen Sie die aktualisierte Tabelle und den Status.', N'Unter Juristische Personen klicken Sie mit Schreibrecht und bei offenem Zeitraum auf Neuer Eintrag, erfassen die Pflichtfelder und wählen Speichern. Der Stift bearbeitet den Eintrag, Bestätigen verifiziert ihn, Löschen entfernt die juristische Person endgültig, wenn ihr keine Limite zugeordnet sind. Prüfen Sie die aktualisierte Tabelle und den Status.');

        UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME()
        FROM dbo.CODELIST_VALUES AS entry
        JOIN @labels AS seed ON entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS
        WHERE entry.DEFINITION_ID = @packs
            AND (entry.ID16 = seed.PreviousLabel OR entry.ID16 = seed.ResourceKey OR NULLIF(LTRIM(RTRIM(entry.ID16)), N'') IS NULL);
        DECLARE @updated int = @@ROWCOUNT;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Legal entity deletion', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM @labels AS seed
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES
            WHERE DEFINITION_ID = @packs AND ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS
        );

        IF @@ROWCOUNT > 0 OR @updated > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
