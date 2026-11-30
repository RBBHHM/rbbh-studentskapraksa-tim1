using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261130123000_SeedRegistryImportLabels")]
public sealed class SeedRegistryImportLabels : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        IF @packs IS NULL RETURN;

        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID16, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Registry', seed.Label, 'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'person.family-members', N'Članovi porodice'),
            (N'EN', N'person.family-members', N'Family members'),
            (N'DE', N'person.family-members', N'Familienangehörige'),
            (N'BS', N'import.download-template', N'Preuzmi predložak'),
            (N'EN', N'import.download-template', N'Download template'),
            (N'DE', N'import.download-template', N'Vorlage herunterladen')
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
