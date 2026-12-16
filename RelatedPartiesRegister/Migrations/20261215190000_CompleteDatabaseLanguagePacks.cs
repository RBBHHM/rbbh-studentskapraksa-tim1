using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261215190000_CompleteDatabaseLanguagePacks")]
public sealed class CompleteDatabaseLanguagePacks : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        using var stream = typeof(CompleteDatabaseLanguagePacks).Assembly
            .GetManifestResourceStream("CompleteDatabaseLanguagePacks.json")!;
        using var reader = new StreamReader(stream);
        var seed = reader.ReadToEnd().Replace("'", "''", StringComparison.Ordinal);
        migrationBuilder.Sql($"""
            DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = N'LANGUAGE_PACKS' AND IS_ACTIVE = 1);
            IF @packs IS NULL
                THROW 51011, 'An active LANGUAGE_PACKS definition is required.', 1;
            IF NOT EXISTS (SELECT 1 FROM dbo.CODELIST_DEFINITIONS WHERE NAME = N'LANGUAGES' AND IS_ACTIVE = 1)
                THROW 51012, 'An active LANGUAGES definition is required.', 1;

            INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
            SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Application', N'', seed.Label, N'', N'migration', SYSUTCDATETIME()
            FROM OPENJSON(N'{seed}') WITH (
                LanguageCode nvarchar(10) '$.l', ResourceKey nvarchar(200) '$.k', Label nvarchar(4000) '$.v'
            ) AS seed
            WHERE NOT EXISTS (
                SELECT 1 FROM dbo.CODELIST_VALUES AS entry
                WHERE entry.DEFINITION_ID = @packs AND entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);

            IF @@ROWCOUNT > 0
                UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder) { }
}
