using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261209100000_SeedBackendLiteralFallbackResources")]
public sealed class SeedBackendLiteralFallbackResources : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Backend', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'validation.limits.amount.format', N'Unesite ispravan iznos bez separatora hiljada.'),
            (N'BS', N'errors.actor.identity.incomplete.title', N'Identitet nije potpun.'),
            (N'BS', N'errors.actor.identity.incomplete.detail', N'Prijavite se ponovo. Autentificirani email je obavezan.'),
            (N'BS', N'validation.field.generic', N'podaci'),
            (N'EN', N'validation.limits.amount.format', N'Enter a valid amount without thousands separators.'),
            (N'EN', N'errors.actor.identity.incomplete.title', N'Incomplete identity.'),
            (N'EN', N'errors.actor.identity.incomplete.detail', N'Please sign in again. An authenticated email is required.'),
            (N'EN', N'validation.field.generic', N'data'),
            (N'DE', N'validation.limits.amount.format', N'Geben Sie einen gültigen Betrag ohne Tausendertrennzeichen ein.'),
            (N'DE', N'errors.actor.identity.incomplete.title', N'Unvollständige Identität.'),
            (N'DE', N'errors.actor.identity.incomplete.detail', N'Bitte melden Sie sich erneut an. Eine authentifizierte E-Mail-Adresse ist erforderlich.'),
            (N'DE', N'validation.field.generic', N'Daten')
        ) AS seed (LanguageCode, ResourceKey, Label)
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES AS entry
            WHERE entry.DEFINITION_ID = @packs AND entry.ID12 = seed.LanguageCode AND entry.ID13 = seed.ResourceKey);

        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Preserve language pack resources, including administrator edits.
    }
}
