using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261128170000_TrackReleaseNotes")]
public sealed class TrackReleaseNotes : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable("TRACKED_RELEASES", table => new
        {
            ID = table.Column<long>("bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
            ENVIRONMENT = table.Column<string>("nvarchar(4)", maxLength: 4, nullable: false),
            VERSION = table.Column<string>("nvarchar(50)", maxLength: 50, nullable: false),
            HEAD = table.Column<string>("nvarchar(40)", maxLength: 40, nullable: false),
            PREVIOUS_HEAD = table.Column<string>("nvarchar(40)", maxLength: 40, nullable: true),
            COMMITS_JSON = table.Column<string>("nvarchar(max)", nullable: false),
            COMMIT_COUNT = table.Column<int>("int", nullable: false),
            COMMENT = table.Column<string>("nvarchar(max)", maxLength: 12000, nullable: false),
            CREATED_AT = table.Column<DateTimeOffset>("datetimeoffset", nullable: false),
            MODIFIED_AT = table.Column<DateTimeOffset>("datetimeoffset", nullable: true),
            MODIFIED_BY = table.Column<string>("nvarchar(200)", maxLength: 200, nullable: true)
        }, constraints: table => table.PrimaryKey("PK_TRACKED_RELEASES", row => row.ID));
        migrationBuilder.CreateIndex("IX_TRACKED_RELEASES_ENVIRONMENT_VERSION", "TRACKED_RELEASES", new[] { "ENVIRONMENT", "VERSION" }, unique: true);
        migrationBuilder.CreateIndex("IX_TRACKED_RELEASES_ENVIRONMENT_CREATED_AT_ID", "TRACKED_RELEASES", new[] { "ENVIRONMENT", "CREATED_AT", "ID" });

        migrationBuilder.Sql("""
            IF NOT EXISTS (SELECT 1 FROM dbo.ROLES WHERE NAME = 'IT_ADMIN')
                INSERT dbo.ROLES (ID, IS_ACTIVE, NAME, CREATED_BY, CREATED_AT)
                VALUES (NEXT VALUE FOR dbo.RolesIdSequence, 1, 'IT_ADMIN', 'migration', SYSUTCDATETIME());
            IF NOT EXISTS (SELECT 1 FROM dbo.PERMISSIONS WHERE CODE = 'RELEASE_NOTES_MANAGE')
                INSERT dbo.PERMISSIONS (ID, IS_ACTIVE, MODULE, CODE)
                VALUES (NEXT VALUE FOR dbo.PermissionsIdSequence, 1, 'RELEASE_NOTES', 'RELEASE_NOTES_MANAGE');
            INSERT dbo.ROLE_PERMISSIONS (ROLE_ID, PERMISSION_ID)
            SELECT roleRow.ID, permissionRow.ID
            FROM dbo.ROLES AS roleRow CROSS JOIN dbo.PERMISSIONS AS permissionRow
            WHERE roleRow.NAME IN ('admin', 'IT_ADMIN') AND permissionRow.CODE = 'RELEASE_NOTES_MANAGE'
              AND NOT EXISTS (SELECT 1 FROM dbo.ROLE_PERMISSIONS AS grantRow
                              WHERE grantRow.ROLE_ID = roleRow.ID AND grantRow.PERMISSION_ID = permissionRow.ID);

            DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
            IF @packs IS NULL RETURN;
            DECLARE @labels TABLE (LanguageCode nvarchar(10) COLLATE Latin1_General_100_CI_AS,
                ResourceKey nvarchar(200) COLLATE Latin1_General_100_CI_AS, Label nvarchar(4000));
            INSERT @labels VALUES
            (N'BS', N'users.role.it-admin', N'IT administrator'),
            (N'BS', N'release.edit-comment', N'Uredi komentar'),
            (N'BS', N'release.comment', N'Komentar verzije'),
            (N'BS', N'release.commits', N'Obuhvaćeni commitovi'),
            (N'BS', N'release.older', N'Prethodne GitHub verzije'),
            (N'BS', N'notifications.release.update.title', N'Ažuriraj bilješke za {environment}'),
            (N'BS', N'notifications.release.update.body', N'Verzija {version} je spremna. Otvori bilješke i dopuni komentar.'),
            (N'BS', N'release.saved', N'Komentar sačuvan.'),
            (N'BS', N'release.pending', N'Čeka komentar'),
            (N'EN', N'users.role.it-admin', N'IT administrator'),
            (N'EN', N'release.edit-comment', N'Edit comment'),
            (N'EN', N'release.comment', N'Release comment'),
            (N'EN', N'release.commits', N'Included commits'),
            (N'EN', N'release.older', N'Earlier GitHub releases'),
            (N'EN', N'notifications.release.update.title', N'Update {environment} release notes'),
            (N'EN', N'notifications.release.update.body', N'Version {version} is ready. Open the release notes and add a comment.'),
            (N'EN', N'release.saved', N'Comment saved.'),
            (N'EN', N'release.pending', N'Awaiting comment'),
            (N'DE', N'users.role.it-admin', N'IT-Administrator'),
            (N'DE', N'release.edit-comment', N'Kommentar bearbeiten'),
            (N'DE', N'release.comment', N'Versionskommentar'),
            (N'DE', N'release.commits', N'Enthaltene Commits'),
            (N'DE', N'release.older', N'Frühere GitHub-Versionen'),
            (N'DE', N'notifications.release.update.title', N'Versionshinweise für {environment} aktualisieren'),
            (N'DE', N'notifications.release.update.body', N'Version {version} ist bereit. Versionshinweise öffnen und Kommentar ergänzen.'),
            (N'DE', N'release.saved', N'Kommentar gespeichert.'),
            (N'DE', N'release.pending', N'Kommentar ausstehend');
            INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
            SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Release notes', N'', seed.Label, N'', 'migration', SYSUTCDATETIME()
            FROM @labels AS seed WHERE NOT EXISTS (
                SELECT 1 FROM dbo.CODELIST_VALUES AS entry WHERE entry.DEFINITION_ID = @packs
                AND entry.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS AND entry.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DELETE FROM dbo.PERMISSIONS WHERE CODE = 'RELEASE_NOTES_MANAGE';");
        migrationBuilder.DropTable("TRACKED_RELEASES");
    }
}
