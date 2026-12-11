using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace RBBH.ConnectedParties.Api.Migrations
{
    /// <inheritdoc />
    public partial class SeedUnlockRequestAndRecordStatusCodebooks : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            IF NOT EXISTS (SELECT 1 FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'UNLOCK_REQUEST_STATUS')
                INSERT dbo.CODELIST_DEFINITIONS (NAME, DESCRIPTION, IS_ACTIVE, IS_SYSTEM_REQUIRED, CREATED_BY, CREATED_AT)
                VALUES ('UNLOCK_REQUEST_STATUS', N'Period unlock request workflow statuses (PeriodWorkflow.cs)', 1, 1, 'migration', SYSUTCDATETIME());
            IF NOT EXISTS (SELECT 1 FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'RECORD_STATUS_LEGEND')
                INSERT dbo.CODELIST_DEFINITIONS (NAME, DESCRIPTION, IS_ACTIVE, IS_SYSTEM_REQUIRED, CREATED_BY, CREATED_AT)
                VALUES ('RECORD_STATUS_LEGEND', N'Record status indicator kinds shown in the user guide legend (Indicator.razor)', 1, 1, 'migration', SYSUTCDATETIME());

            DECLARE @unlockStatus bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'UNLOCK_REQUEST_STATUS');
            DECLARE @recordLegend bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'RECORD_STATUS_LEGEND');

            INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID15, ID17, IS_ACTIVE, CREATED_BY, CREATED_AT)
            SELECT @unlockStatus, seed.Kod, seed.Naziv, 1, 'migration', SYSUTCDATETIME()
            FROM (VALUES
                (N'PENDING', N'Pending'),
                (N'NEEDS_INFO', N'Needs info'),
                (N'APPROVED', N'Approved'),
                (N'REJECTED', N'Rejected')
            ) AS seed(Kod, Naziv)
            WHERE NOT EXISTS (SELECT 1 FROM dbo.CODELIST_VALUES WHERE DEFINITION_ID = @unlockStatus AND ID15 = seed.Kod);

            INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID15, ID17, IS_ACTIVE, CREATED_BY, CREATED_AT)
            SELECT @recordLegend, seed.Kod, seed.Naziv, 1, 'migration', SYSUTCDATETIME()
            FROM (VALUES
                (N'draft', N'Draft'),
                (N'verified', N'Verified'),
                (N'rejected', N'Rejected'),
                (N'inactive', N'Inactive')
            ) AS seed(Kod, Naziv)
            WHERE NOT EXISTS (SELECT 1 FROM dbo.CODELIST_VALUES WHERE DEFINITION_ID = @recordLegend AND ID15 = seed.Kod);

            DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
            IF @packs IS NOT NULL
            INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID16, CREATED_BY, CREATED_AT)
            SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Codebooks', seed.Label, 'migration', SYSUTCDATETIME()
            FROM (VALUES
                (N'BS', N'codes.delete.system-required', N'Ova vrijednost je dio osnovnog radnog procesa aplikacije i ne može se obrisati.'),
                (N'EN', N'codes.delete.system-required', N'This value is part of the application''s core workflow and cannot be deleted.'),
                (N'DE', N'codes.delete.system-required', N'Dieser Wert ist Teil des Kern-Workflows der Anwendung und kann nicht gelöscht werden.')
            ) AS seed(LanguageCode, ResourceKey, Label)
            WHERE NOT EXISTS (SELECT 1 FROM dbo.CODELIST_VALUES WHERE DEFINITION_ID = @packs AND ID12 = seed.LanguageCode AND ID13 = seed.ResourceKey);
            """);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
            DELETE v FROM dbo.CODELIST_VALUES v
                JOIN dbo.CODELIST_DEFINITIONS d ON d.ID = v.DEFINITION_ID
                WHERE d.NAME IN ('UNLOCK_REQUEST_STATUS', 'RECORD_STATUS_LEGEND');
            DELETE FROM dbo.CODELIST_DEFINITIONS WHERE NAME IN ('UNLOCK_REQUEST_STATUS', 'RECORD_STATUS_LEGEND');
            DELETE v FROM dbo.CODELIST_VALUES v
                JOIN dbo.CODELIST_DEFINITIONS d ON d.ID = v.DEFINITION_ID
                WHERE d.NAME = 'LANGUAGE_PACKS' AND v.ID13 = N'codes.delete.system-required';
            """);
    }
}
