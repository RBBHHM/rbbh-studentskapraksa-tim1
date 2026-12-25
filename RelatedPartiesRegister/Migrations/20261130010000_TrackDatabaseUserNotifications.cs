using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261130010000_TrackDatabaseUserNotifications")]
public sealed class TrackDatabaseUserNotifications : Migration
{
    // Dynamic batches also work inside EF's idempotent deployment scripts.
    private static void Define(MigrationBuilder migration, string sql) =>
        migration.Sql("EXEC(N'" + sql.Replace("'", "''") + "')");

    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            CREATE TABLE dbo.USER_NOTICE_ROLE_STATE (
                USER_ID bigint NOT NULL PRIMARY KEY,
                ROLE_JSON nvarchar(max) NOT NULL
            );
            CREATE TABLE dbo.USER_NOTICE_EVENTS (
                ID bigint IDENTITY PRIMARY KEY,
                TRANSACTION_ID bigint NOT NULL,
                USER_ID bigint NOT NULL,
                KIND nvarchar(20) NOT NULL,
                EMAIL nvarchar(200) NOT NULL,
                FULL_NAME nvarchar(100) NOT NULL,
                BEFORE_ROLES nvarchar(max) NULL,
                AFTER_ROLES nvarchar(max) NULL,
                ROLE_NAMES nvarchar(max) NULL,
                CREATED_AT datetime2 NOT NULL
            );
            CREATE INDEX IX_USER_NOTICE_EVENTS_TRANSACTION
                ON dbo.USER_NOTICE_EVENTS (TRANSACTION_ID, USER_ID, KIND);
            CREATE TABLE dbo.USER_NOTICE_APP_RECEIPTS (
                TRANSACTION_ID bigint NOT NULL,
                USER_ID bigint NOT NULL,
                KIND nvarchar(20) NOT NULL,
                PRIMARY KEY (TRANSACTION_ID, USER_ID, KIND)
            );
            -- Existing accounts are the baseline, not new registrations.
            INSERT dbo.USER_NOTICE_ROLE_STATE (USER_ID, ROLE_JSON)
            SELECT u.ID, COALESCE((SELECT r.ID AS id, r.NAME AS name
                FROM dbo.USER_ROLES ur JOIN dbo.ROLES r ON r.ID = ur.ROLE_ID
                WHERE ur.USER_ID = u.ID AND ur.IS_ACTIVE = 1 AND r.IS_ACTIVE = 1 AND r.NAME <> N'gost'
                ORDER BY r.ID FOR JSON PATH), N'[]')
            FROM dbo.APP_USERS u;
            """);

        Define(migrationBuilder, """
            CREATE TRIGGER dbo.TR_APP_USERS_USER_NOTICES ON dbo.APP_USERS AFTER INSERT, UPDATE, DELETE
            AS
            BEGIN
                SET NOCOUNT ON;
                DECLARE @tx bigint = CURRENT_TRANSACTION_ID();
                DECLARE @now datetime2 = SYSUTCDATETIME();

                INSERT dbo.USER_NOTICE_ROLE_STATE (USER_ID, ROLE_JSON)
                SELECT i.ID, N'[]' FROM inserted i LEFT JOIN deleted d ON d.ID = i.ID WHERE d.ID IS NULL;

                INSERT dbo.USER_NOTICE_EVENTS (TRANSACTION_ID, USER_ID, KIND, EMAIL, FULL_NAME, CREATED_AT)
                SELECT @tx, i.ID, N'welcome', i.EMAIL, i.FIRST_NAME, @now
                FROM inserted i LEFT JOIN deleted d ON d.ID = i.ID WHERE d.ID IS NULL;

                -- Deletion of assignments is normally executed before deletion of the account.
                -- Suppress that transaction's intermediate role-removal notice.
                DELETE e FROM dbo.USER_NOTICE_EVENTS e JOIN deleted d ON d.ID = e.USER_ID
                LEFT JOIN inserted i ON i.ID = d.ID
                WHERE i.ID IS NULL AND e.TRANSACTION_ID = @tx AND e.KIND = N'roles';

                INSERT dbo.USER_NOTICE_EVENTS (TRANSACTION_ID, USER_ID, KIND, EMAIL, FULL_NAME, CREATED_AT)
                SELECT @tx, d.ID, N'deleted', d.EMAIL, d.FIRST_NAME, @now
                FROM deleted d LEFT JOIN inserted i ON i.ID = d.ID WHERE i.ID IS NULL;

                DELETE s FROM dbo.USER_NOTICE_ROLE_STATE s JOIN deleted d ON d.ID = s.USER_ID
                LEFT JOIN inserted i ON i.ID = d.ID WHERE i.ID IS NULL;

                INSERT dbo.USER_NOTICE_EVENTS (TRANSACTION_ID, USER_ID, KIND, EMAIL, FULL_NAME, CREATED_AT)
                SELECT @tx, i.ID, CASE WHEN i.IS_ACTIVE = 1 THEN N'reactivated' ELSE N'deactivated' END,
                    i.EMAIL, i.FIRST_NAME, @now
                FROM inserted i JOIN deleted d ON d.ID = i.ID WHERE i.IS_ACTIVE <> d.IS_ACTIVE;
            END
            """);

        UserNoticeRoleTriggers.Install(migrationBuilder);

        // Application-origin notices are already in the outbox. Record their
        // transaction identity to avoid a second copy regardless of EF statement order.
        Define(migrationBuilder, """
            CREATE TRIGGER dbo.TR_NOTIFICATIONS_ACCOUNT_RECEIPTS ON dbo.NOTIFICATIONS AFTER INSERT
            AS
            BEGIN
                SET NOCOUNT ON;
                DECLARE @tx bigint = CURRENT_TRANSACTION_ID();
                INSERT dbo.USER_NOTICE_APP_RECEIPTS (TRANSACTION_ID, USER_ID, KIND)
                SELECT DISTINCT @tx, receipt.USER_ID, receipt.KIND
                FROM inserted i
                CROSS APPLY (SELECT
                    TRY_CONVERT(bigint, PARSENAME(REPLACE(LEFT(i.EVENT_KEY,
                        CASE WHEN CHARINDEX(':', i.EVENT_KEY, 9) > 0 THEN CHARINDEX(':', i.EVENT_KEY, 9) - 1 ELSE 0 END), ':', '.'), 1)) AS USER_ID,
                    CASE WHEN i.TITLE_KEY LIKE N'notifications.account.roles.%' THEN N'roles'
                    ELSE REPLACE(REPLACE(i.TITLE_KEY, N'notifications.account.', N''), N'.title', N'') END AS KIND) receipt
                WHERE i.EVENT_KEY LIKE N'account:%' AND i.TITLE_KEY LIKE N'notifications.account.%.title'
                    AND receipt.USER_ID IS NOT NULL AND LEN(receipt.KIND) <= 20
                    AND NOT EXISTS (SELECT 1 FROM dbo.USER_NOTICE_APP_RECEIPTS previous
                        WHERE previous.TRANSACTION_ID = @tx AND previous.USER_ID = receipt.USER_ID
                            AND previous.KIND = receipt.KIND);
            END
            """);

    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER dbo.TR_NOTIFICATIONS_ACCOUNT_RECEIPTS;
            DROP TRIGGER dbo.TR_ROLES_USER_NOTICES;
            DROP TRIGGER dbo.TR_USER_ROLES_USER_NOTICES;
            DROP TRIGGER dbo.TR_APP_USERS_USER_NOTICES;
            DROP PROCEDURE IF EXISTS dbo.StageUserLifecycleNotices;
            DROP PROCEDURE IF EXISTS dbo.CaptureUserRoleNotices;
            DROP TABLE dbo.USER_NOTICE_APP_RECEIPTS;
            DROP TABLE dbo.USER_NOTICE_EVENTS;
            DROP TABLE dbo.USER_NOTICE_ROLE_STATE;
            """);
    }
}
