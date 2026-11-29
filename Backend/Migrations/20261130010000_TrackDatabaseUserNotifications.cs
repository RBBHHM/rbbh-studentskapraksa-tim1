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
            CREATE PROCEDURE dbo.CaptureUserRoleNotices @ids nvarchar(max)
            AS
            BEGIN
                SET NOCOUNT ON;
                DECLARE @tx bigint = CURRENT_TRANSACTION_ID();
                DECLARE @now datetime2 = SYSUTCDATETIME();
                DECLARE @changes TABLE (
                    USER_ID bigint PRIMARY KEY, EMAIL nvarchar(200), FULL_NAME nvarchar(100),
                    BEFORE_ROLES nvarchar(max), AFTER_ROLES nvarchar(max), ROLE_NAMES nvarchar(max)
                );
                INSERT @changes
                SELECT u.ID, u.EMAIL, u.FIRST_NAME, s.ROLE_JSON,
                    currentRoles.ROLE_JSON, COALESCE(currentNames.ROLE_NAMES, N'')
                FROM OPENJSON(@ids) WITH (id bigint '$.id') ids
                JOIN dbo.APP_USERS u ON u.ID = ids.id
                JOIN dbo.USER_NOTICE_ROLE_STATE s WITH (UPDLOCK, HOLDLOCK) ON s.USER_ID = u.ID
                CROSS APPLY (SELECT COALESCE((SELECT r.ID AS id, r.NAME AS name
                    FROM dbo.USER_ROLES ur JOIN dbo.ROLES r ON r.ID = ur.ROLE_ID
                    WHERE ur.USER_ID = u.ID AND ur.IS_ACTIVE = 1 AND r.IS_ACTIVE = 1 AND r.NAME <> N'gost'
                    ORDER BY r.ID FOR JSON PATH), N'[]') AS ROLE_JSON) currentRoles
                CROSS APPLY (SELECT STRING_AGG(CONVERT(nvarchar(max), r.NAME), N', ')
                    WITHIN GROUP (ORDER BY r.NAME, r.ID) AS ROLE_NAMES
                    FROM dbo.USER_ROLES ur JOIN dbo.ROLES r ON r.ID = ur.ROLE_ID
                    WHERE ur.USER_ID = u.ID AND ur.IS_ACTIVE = 1 AND r.IS_ACTIVE = 1 AND r.NAME <> N'gost') currentNames
                WHERE s.ROLE_JSON COLLATE Latin1_General_100_BIN2 <> currentRoles.ROLE_JSON COLLATE Latin1_General_100_BIN2;

                -- Keep the original before-state and final after-state of the transaction.
                UPDATE e SET AFTER_ROLES = c.AFTER_ROLES, ROLE_NAMES = c.ROLE_NAMES,
                    EMAIL = c.EMAIL, FULL_NAME = c.FULL_NAME
                FROM dbo.USER_NOTICE_EVENTS e JOIN @changes c ON c.USER_ID = e.USER_ID
                WHERE e.TRANSACTION_ID = @tx AND e.KIND = N'roles';

                INSERT dbo.USER_NOTICE_EVENTS
                    (TRANSACTION_ID, USER_ID, KIND, EMAIL, FULL_NAME, BEFORE_ROLES, AFTER_ROLES, ROLE_NAMES, CREATED_AT)
                SELECT @tx, c.USER_ID, N'roles', c.EMAIL, c.FULL_NAME, c.BEFORE_ROLES, c.AFTER_ROLES, c.ROLE_NAMES, @now
                FROM @changes c WHERE NOT EXISTS (
                    SELECT 1 FROM dbo.USER_NOTICE_EVENTS e
                    WHERE e.TRANSACTION_ID = @tx AND e.USER_ID = c.USER_ID AND e.KIND = N'roles');

                UPDATE s SET ROLE_JSON = c.AFTER_ROLES
                FROM dbo.USER_NOTICE_ROLE_STATE s JOIN @changes c ON c.USER_ID = s.USER_ID;
                -- A transaction that restores the original role set is not a change.
                DELETE FROM dbo.USER_NOTICE_EVENTS WHERE TRANSACTION_ID = @tx AND KIND = N'roles'
                    AND BEFORE_ROLES COLLATE Latin1_General_100_BIN2 = AFTER_ROLES COLLATE Latin1_General_100_BIN2;
            END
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

        Define(migrationBuilder, """
            CREATE TRIGGER dbo.TR_USER_ROLES_USER_NOTICES ON dbo.USER_ROLES AFTER INSERT, UPDATE, DELETE
            AS
            BEGIN
                SET NOCOUNT ON;
                DECLARE @ids nvarchar(max) = (SELECT USER_ID AS id
                    FROM (SELECT USER_ID FROM inserted UNION SELECT USER_ID FROM deleted) affected FOR JSON PATH);
                IF @ids IS NOT NULL AND @ids <> N'[]' EXEC dbo.CaptureUserRoleNotices @ids;
            END
            """);

        Define(migrationBuilder, """
            CREATE TRIGGER dbo.TR_ROLES_USER_NOTICES ON dbo.ROLES AFTER UPDATE
            AS
            BEGIN
                SET NOCOUNT ON;
                IF NOT (UPDATE(NAME) OR UPDATE(IS_ACTIVE)) RETURN;
                DECLARE @ids nvarchar(max) = (SELECT DISTINCT ur.USER_ID AS id
                    FROM dbo.USER_ROLES ur JOIN inserted i ON i.ID = ur.ROLE_ID
                    JOIN deleted d ON d.ID = i.ID
                    WHERE i.IS_ACTIVE <> d.IS_ACTIVE OR
                        i.NAME COLLATE Latin1_General_100_BIN2 <> d.NAME COLLATE Latin1_General_100_BIN2
                    FOR JSON PATH);
                EXEC dbo.CaptureUserRoleNotices @ids;
            END
            """);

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

        Define(migrationBuilder, """
            CREATE PROCEDURE dbo.StageUserLifecycleNotices
            AS
            BEGIN
                SET NOCOUNT ON;
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DECLARE @lock int;
                EXEC @lock = sys.sp_getapplock @Resource = N'UserLifecycleNoticeStaging',
                    @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 0;
                IF @lock < 0 BEGIN ROLLBACK TRANSACTION; RETURN; END;
                SELECT TOP (100) * INTO #batch FROM dbo.USER_NOTICE_EVENTS WITH (UPDLOCK) ORDER BY ID;
                DECLARE @staged TABLE (ID bigint PRIMARY KEY);
                INSERT dbo.NOTIFICATIONS (ID, RECIPIENT_APP_USER_ID, RECIPIENT_SUBJECT, RECIPIENT_EMAIL, EVENT_KEY,
                    TITLE_KEY, BODY_KEY, PARAMETERS_JSON, ROUTE, CREATED_AT)
                OUTPUT inserted.ID INTO @staged
                SELECT NEXT VALUE FOR dbo.NotificationsIdSequence,
                    CASE WHEN b.KIND = N'deleted' THEN NULL ELSE b.USER_ID END,
                    N'', b.EMAIL, CONCAT(N'user-lifecycle:', b.ID),
                    CONCAT(N'notifications.account.', variant.KIND, N'.title'),
                    CONCAT(N'notifications.account.', variant.KIND, N'.body'),
                    (SELECT b.FULL_NAME AS name, COALESCE(b.ROLE_NAMES, N'') AS roles FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                    CASE WHEN b.KIND IN (N'deleted', N'deactivated') THEN N'' ELSE N'/app/profile' END,
                    b.CREATED_AT
                FROM #batch b
                CROSS APPLY (SELECT CASE WHEN b.KIND <> N'roles' THEN b.KIND
                    WHEN b.AFTER_ROLES = N'[]' THEN N'roles.removed'
                    WHEN b.BEFORE_ROLES = N'[]' THEN N'roles.assigned'
                    ELSE N'roles.changed' END AS KIND) variant
                WHERE NOT EXISTS (SELECT 1 FROM dbo.USER_NOTICE_APP_RECEIPTS a
                    WHERE a.TRANSACTION_ID = b.TRANSACTION_ID AND a.USER_ID = b.USER_ID AND a.KIND = b.KIND);
                INSERT dbo.NOTIFICATION_DELIVERIES (NOTIFICATION_ID, ATTEMPTS, NEXT_ATTEMPT_AT)
                SELECT ID, 0, SYSUTCDATETIME() FROM @staged;
                DELETE e FROM dbo.USER_NOTICE_EVENTS e JOIN #batch b ON b.ID = e.ID;
                DELETE a FROM dbo.USER_NOTICE_APP_RECEIPTS a
                WHERE NOT EXISTS (SELECT 1 FROM dbo.USER_NOTICE_EVENTS e
                    WHERE e.TRANSACTION_ID = a.TRANSACTION_ID AND e.USER_ID = a.USER_ID AND e.KIND = a.KIND);
                COMMIT TRANSACTION;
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
            DROP PROCEDURE dbo.StageUserLifecycleNotices;
            DROP PROCEDURE dbo.CaptureUserRoleNotices;
            DROP TABLE dbo.USER_NOTICE_APP_RECEIPTS;
            DROP TABLE dbo.USER_NOTICE_EVENTS;
            DROP TABLE dbo.USER_NOTICE_ROLE_STATE;
            """);
    }
}
