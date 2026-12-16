using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261129165000_SeedPhysicalPersonReferenceChoices")]
public sealed class SeedPhysicalPersonReferenceChoices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        IF NOT EXISTS (SELECT 1 FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'OSNOV_POSEBNOG_ODNOSA')
            INSERT dbo.CODELIST_DEFINITIONS (NAME, DESCRIPTION, IS_ACTIVE, IS_SYSTEM_REQUIRED, CREATED_BY, CREATED_AT,
                COLUMN_NAME_15, COLUMN_NAME_17, COLUMN_NAME_18, COLUMN_POSITION_15, COLUMN_POSITION_17, COLUMN_POSITION_18)
            VALUES ('OSNOV_POSEBNOG_ODNOSA', N'Osnov posebnog odnosa', 1, 1, 'migration', SYSUTCDATETIME(),
                'VALUE_KEY', 'NAME', 'DESCRIPTION', 1, 2, 3);

        DECLARE @special bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'OSNOV_POSEBNOG_ODNOSA');
        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, IS_ACTIVE, ID15, ID17, CREATED_BY, CREATED_AT)
        SELECT @special, 1, seed.Code, seed.Label, 'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'NADZORNI_ODBOR', N'Član nadzornog odbora banke'),
            (N'UPRAVA', N'Član Uprave Banke'),
            (N'NKF', N'Nosilac ključne funkcije'),
            (N'PROKURISTA', N'Prokurista banke'),
            (N'B1', N'B1'),
            (N'UZA_PORODICA', N'Član uže porodice povezanog lica')
        ) AS seed(Code, Label)
        WHERE NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES AS item
            WHERE item.DEFINITION_ID = @special AND item.ID15 = seed.Code COLLATE Latin1_General_100_CI_AS);
        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @special;

        DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
        INSERT dbo.CODELIST_VALUES (DEFINITION_ID, IS_ACTIVE, ID12, ID13, ID14, ID16, CREATED_BY, CREATED_AT)
        SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Individuals', seed.Label, 'migration', SYSUTCDATETIME()
        FROM (VALUES
            (N'BS', N'person.expired', N'Isteklo'),
            (N'EN', N'person.expired', N'Expired'),
            (N'DE', N'person.expired', N'Abgelaufen'),
            (N'BS', N'person.special-bases-unavailable', N'Šifrarnik osnova posebnog odnosa trenutno nije dostupan.'),
            (N'EN', N'person.special-bases-unavailable', N'The special relationship basis codebook is currently unavailable.'),
            (N'DE', N'person.special-bases-unavailable', N'Die Schlüsselliste für besondere Beziehungen ist derzeit nicht verfügbar.')
        ) AS seed(LanguageCode, ResourceKey, Label)
        WHERE @packs IS NOT NULL AND NOT EXISTS (
            SELECT 1 FROM dbo.CODELIST_VALUES AS item
            WHERE item.DEFINITION_ID = @packs
              AND item.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS
              AND item.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);
        IF @@ROWCOUNT > 0
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
