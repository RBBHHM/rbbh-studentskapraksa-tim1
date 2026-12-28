using Microsoft.EntityFrameworkCore.Migrations;

namespace RBBH.ConnectedParties.Api.Migrations;

// Shared definitions for fresh installs and upgrades from the procedure-based schema.
internal static class UserNoticeRoleTriggers
{
    internal static void Install(MigrationBuilder migration)
    {
        Define(migration, """
            CREATE OR ALTER TRIGGER dbo.TR_USER_ROLES_USER_NOTICES ON dbo.USER_ROLES AFTER INSERT, UPDATE, DELETE
            AS
            BEGIN
                SET NOCOUNT ON;
                DECLARE @ids nvarchar(max) = (SELECT USER_ID AS id
                    FROM (SELECT USER_ID FROM inserted UNION SELECT USER_ID FROM deleted) affected FOR JSON PATH);
                IF @ids IS NULL OR @ids = N'[]' RETURN;
            """ + "\n" + CaptureChanges + "\nEND");
        Define(migration, """
            CREATE OR ALTER TRIGGER dbo.TR_ROLES_USER_NOTICES ON dbo.ROLES AFTER UPDATE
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
                IF @ids IS NULL OR @ids = N'[]' RETURN;
            """ + "\n" + CaptureChanges + "\nEND");
    }

    private static void Define(MigrationBuilder migration, string sql) =>
        migration.Sql("EXEC(N'" + sql.Replace("'", "''") + "')");

    private const string CaptureChanges = """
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
            """;
}
