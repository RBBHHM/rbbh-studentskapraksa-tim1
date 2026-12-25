using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261210120000_SeedRegistryInputValidation")]
public sealed class SeedRegistryInputValidation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Validation', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'validation.registry.fba.resident.forbidden', N'FBA ID se ne smije popuniti za rezidentno pravno lice.'),
            (N'EN', N'validation.registry.fba.resident.forbidden', N'FBA ID must be empty for resident legal entities.'),
            (N'DE', N'validation.registry.fba.resident.forbidden', N'Bei gebietsansässigen juristischen Personen muss die FBA-ID leer bleiben.'),
            (N'BS', N'validation.registry.tax.nonresident.forbidden', N'Porezni broj se ne smije popuniti za nerezidentno pravno lice.'),
            (N'EN', N'validation.registry.tax.nonresident.forbidden', N'Tax number must be empty for non-resident legal entities.'),
            (N'DE', N'validation.registry.tax.nonresident.forbidden', N'Bei gebietsfremden juristischen Personen muss die Steuernummer leer bleiben.'),
            (N'BS', N'validation.person.link.forbidden', N'Povezano fizičko lice se može navesti samo za člana uže porodice.'),
            (N'EN', N'validation.person.link.forbidden', N'A related person can be specified only for an immediate family member.'),
            (N'DE', N'validation.person.link.forbidden', N'Eine verbundene Person kann nur für ein unmittelbares Familienmitglied angegeben werden.'),
            (N'BS', N'validation.person.family.flag.conflict', N'Vrijednost u koloni nije dozvoljena za člana uže porodice.'),
            (N'EN', N'validation.person.family.flag.conflict', N'This column value is not allowed for an immediate family member.'),
            (N'DE', N'validation.person.family.flag.conflict', N'Dieser Spaltenwert ist für ein unmittelbares Familienmitglied unzulässig.')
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
