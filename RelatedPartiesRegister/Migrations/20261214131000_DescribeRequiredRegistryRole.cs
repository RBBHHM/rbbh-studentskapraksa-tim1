using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261214131000_DescribeRequiredRegistryRole")]
public sealed class DescribeRequiredRegistryRole : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = N'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;
        DECLARE @key nvarchar(200) = N'errors.verification.shared.role.required';
        DECLARE @labels TABLE (LanguageCode nvarchar(10), PreviousLabel nvarchar(4000), Label nvarchar(4000));
        INSERT @labels VALUES
            (N'BS', N'Za verifikaciju morate imati aktivnu rolu koju dijelite s autorom zapisa i pravo izmjene ovog registra.', N'Autor i verifikator moraju imati aktivnu rolu odgovarajućeg registra. Za fizička lica potrebna je rola FL, a za pravna lica PL. Verifikator mora imati i pravo izmjene.'),
            (N'EN', N'Verification requires an active role shared with the record creator and edit permission for this register.', N'The creator and reviewer must both have the active role for this register. Natural persons require FL and legal entities require PL. The reviewer also needs edit permission.'),
            (N'DE', N'Für die Verifizierung benötigen Sie eine gemeinsame aktive Rolle mit der Person, die den Eintrag erstellt hat, und Bearbeitungsrechte für dieses Register.', N'Die erstellende und die prüfende Person benötigen die aktive Rolle des jeweiligen Registers. Für Privatpersonen ist FL erforderlich, für juristische Personen PL. Die prüfende Person benötigt zusätzlich Bearbeitungsrechte.');

        UPDATE entry SET ID16 = seed.Label, MODIFIED_AT = SYSUTCDATETIME()
        FROM dbo.CODELIST_VALUES AS entry
        JOIN @labels AS seed ON entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS
        WHERE entry.DEFINITION_ID = @packs AND entry.ID13 = @key
            AND (entry.ID16 = seed.PreviousLabel OR entry.ID16 = @key OR NULLIF(LTRIM(RTRIM(entry.ID16)), N'') IS NULL);

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, @key, N'Verification', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
        FROM @labels AS seed
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES WHERE DEFINITION_ID = @packs AND ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND ID13 = @key);

        UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
