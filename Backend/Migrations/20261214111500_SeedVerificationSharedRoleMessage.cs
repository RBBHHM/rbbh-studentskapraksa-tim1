using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261214111500_SeedVerificationSharedRoleMessage")]
public sealed class SeedVerificationSharedRoleMessage : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = N'LANGUAGE_PACKS');
        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, label.LanguageCode, N'errors.verification.shared.role.required', N'Verification', N'', label.Text, N'', N'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'Zapis može verifikovati drugi korisnik s istom aktivnom rolom koja ima pravo izmjene tog registra.'),
            (N'EN', N'This record can be verified by another user who shares an active role with edit permission for this register.'),
            (N'DE', N'Diesen Eintrag kann eine andere Person mit derselben aktiven Rolle und Bearbeitungsberechtigung für dieses Register verifizieren.')
        ) AS label(LanguageCode, Text)
        WHERE @packs IS NOT NULL AND NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES WHERE DEFINITION_ID = @packs
                AND ID12 = label.LanguageCode COLLATE Latin1_General_100_CI_AS AND ID13 = N'errors.verification.shared.role.required');
        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
