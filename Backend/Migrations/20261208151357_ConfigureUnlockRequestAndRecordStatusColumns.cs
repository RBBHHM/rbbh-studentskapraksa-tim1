using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RBBH.ConnectedParties.Api.Migrations
{
    /// <inheritdoc />
    public partial class ConfigureUnlockRequestAndRecordStatusColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            -- The seed migration (20261208121346_SeedUnlockRequestAndRecordStatusCodebooks)
            -- inserted the two definitions directly with raw SQL and never configured their
            -- reference-field columns, unlike CodebookDefinitions.ConfigureReferenceFields
            -- (called by CodeListService.Create for every normally-created category). Without
            -- this, the admin Code Lists grid has no column schema to render Kod/Naziv from.
            UPDATE dbo.CODELIST_DEFINITIONS
            SET COLUMN_NAME_15 = N'VALUE_KEY', COLUMN_POSITION_15 = 1,
                COLUMN_NAME_17 = N'NAME', COLUMN_POSITION_17 = 2,
                COLUMN_NAME_18 = N'DESCRIPTION', COLUMN_POSITION_18 = 3
            WHERE NAME IN ('UNLOCK_REQUEST_STATUS', 'RECORD_STATUS_LEGEND')
                AND COLUMN_NAME_15 IS NULL;
            """);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            UPDATE dbo.CODELIST_DEFINITIONS
            SET COLUMN_NAME_15 = NULL, COLUMN_POSITION_15 = NULL,
                COLUMN_NAME_17 = NULL, COLUMN_POSITION_17 = NULL,
                COLUMN_NAME_18 = NULL, COLUMN_POSITION_18 = NULL
            WHERE NAME IN ('UNLOCK_REQUEST_STATUS', 'RECORD_STATUS_LEGEND');
            """);
    }
}
