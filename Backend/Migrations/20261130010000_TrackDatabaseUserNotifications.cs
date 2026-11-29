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
                FULL_NAME nvarchar(201) NOT NULL,
                BEFORE_ROLES nvarchar(max) NULL,
                AFTER_ROLES nvarchar(max) NULL,
                ROLE_NAMES nvarchar(max) NULL,
                CREATED_AT datetime2 NOT NULL
            );
            CREATE INDEX IX_USER_NOTICE_EVENTS_TRANSACTION
                ON dbo.USER_NOTICE_EVENTS (TRANSACTION_ID, USER_ID, KIND);
            -- Existing accounts are the baseline, not new registrations.
            INSERT dbo.USER_NOTICE_ROLE_STATE (USER_ID, ROLE_JSON)
            SELECT u.ID, (SELECT r.ID AS id, r.NAME AS name
                FROM dbo.USER_ROLES ur JOIN dbo.ROLES r ON r.ID = ur.ROLE_ID
                WHERE ur.USER_ID = u.ID AND ur.IS_ACTIVE = 1 AND r.IS_ACTIVE = 1 AND r.NAME <> N'gost'
                ORDER BY r.ID FOR JSON PATH)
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
                    USER_ID bigint PRIMARY KEY, EMAIL nvarchar(200), FULL_NAME nvarchar(201),
                    BEFORE_ROLES nvarchar(max), AFTER_ROLES nvarchar(max), ROLE_NAMES nvarchar(max)
                );
                INSERT @changes
                SELECT u.ID, u.EMAIL, CONCAT(u.FIRST_NAME, N' ', u.LAST_NAME), s.ROLE_JSON,
                    currentRoles.ROLE_JSON, COALESCE(currentNames.ROLE_NAMES, N'—')
                FROM OPENJSON(@ids) WITH (id bigint '$.id') ids
                JOIN dbo.APP_USERS u ON u.ID = ids.id
                JOIN dbo.USER_NOTICE_ROLE_STATE s WITH (UPDLOCK, HOLDLOCK) ON s.USER_ID = u.ID
                CROSS APPLY (SELECT (SELECT r.ID AS id, r.NAME AS name
                    FROM dbo.USER_ROLES ur JOIN dbo.ROLES r ON r.ID = ur.ROLE_ID
                    WHERE ur.USER_ID = u.ID AND ur.IS_ACTIVE = 1 AND r.IS_ACTIVE = 1 AND r.NAME <> N'gost'
                    ORDER BY r.ID FOR JSON PATH) AS ROLE_JSON) currentRoles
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
                SELECT @tx, i.ID, N'welcome', i.EMAIL, CONCAT(i.FIRST_NAME, N' ', i.LAST_NAME), @now
                FROM inserted i LEFT JOIN deleted d ON d.ID = i.ID WHERE d.ID IS NULL;

                -- Deletion of assignments is normally executed before deletion of the account.
                -- Suppress that transaction's intermediate role-removal notice.
                DELETE e FROM dbo.USER_NOTICE_EVENTS e JOIN deleted d ON d.ID = e.USER_ID
                LEFT JOIN inserted i ON i.ID = d.ID
                WHERE i.ID IS NULL AND e.TRANSACTION_ID = @tx AND e.KIND = N'roles';

                INSERT dbo.USER_NOTICE_EVENTS (TRANSACTION_ID, USER_ID, KIND, EMAIL, FULL_NAME, CREATED_AT)
                SELECT @tx, d.ID, N'deleted', d.EMAIL, CONCAT(d.FIRST_NAME, N' ', d.LAST_NAME), @now
                FROM deleted d LEFT JOIN inserted i ON i.ID = d.ID WHERE i.ID IS NULL;

                DELETE s FROM dbo.USER_NOTICE_ROLE_STATE s JOIN deleted d ON d.ID = s.USER_ID
                LEFT JOIN inserted i ON i.ID = d.ID WHERE i.ID IS NULL;

                INSERT dbo.USER_NOTICE_EVENTS (TRANSACTION_ID, USER_ID, KIND, EMAIL, FULL_NAME, CREATED_AT)
                SELECT @tx, i.ID, CASE WHEN i.IS_ACTIVE = 1 THEN N'reactivated' ELSE N'deactivated' END,
                    i.EMAIL, CONCAT(i.FIRST_NAME, N' ', i.LAST_NAME), @now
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
                EXEC dbo.CaptureUserRoleNotices @ids;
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
                INSERT dbo.NOTIFICATIONS (ID, RECIPIENT_SUBJECT, RECIPIENT_EMAIL, EVENT_KEY,
                    TITLE_KEY, BODY_KEY, PARAMETERS_JSON, ROUTE, CREATED_AT)
                OUTPUT inserted.ID INTO @staged
                SELECT NEXT VALUE FOR dbo.NotificationsIdSequence,
                    CONCAT(N'app-user:', USER_ID), EMAIL, CONCAT(N'user-lifecycle:', ID),
                    CONCAT(N'notifications.user.', KIND, N'.title'),
                    CONCAT(N'notifications.user.', KIND, N'.body'),
                    (SELECT b.FULL_NAME AS fullName, b.ROLE_NAMES AS roles FOR JSON PATH, WITHOUT_ARRAY_WRAPPER),
                    CASE WHEN KIND IN (N'deleted', N'deactivated') THEN N'' ELSE N'/app/notifications' END,
                    CREATED_AT
                FROM #batch b;
                INSERT dbo.NOTIFICATION_DELIVERIES (NOTIFICATION_ID, ATTEMPTS, NEXT_ATTEMPT_AT)
                SELECT ID, 0, SYSUTCDATETIME() FROM @staged;
                DELETE e FROM dbo.USER_NOTICE_EVENTS e JOIN #batch b ON b.ID = e.ID;
                COMMIT TRANSACTION;
            END
            """);

        migrationBuilder.Sql("""
            DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
            IF @packs IS NULL RETURN;
            DECLARE @labels TABLE (LanguageCode nvarchar(10) COLLATE Latin1_General_100_CI_AS,
                ResourceKey nvarchar(200) COLLATE Latin1_General_100_CI_AS, Label nvarchar(4000));
            INSERT @labels VALUES
            (N'BS', N'notifications.user.welcome.title', N'Dobro došli u Registar povezanih lica'),
            (N'BS', N'notifications.user.welcome.body', N'Poštovani/a {fullName}, dobro došli! Vaš korisnički račun je kreiran. Za pomoć pri pristupu obratite se administratoru aplikacije. Želimo vam uspješan rad.'),
            (N'BS', N'notifications.user.roles.title', N'Ažurirane korisničke role'),
            (N'BS', N'notifications.user.roles.body', N'Poštovani/a {fullName}, vaše dodijeljene role su ažurirane. Trenutno dodijeljene role: {roles}. Znak — znači da nemate dodatno dodijeljenih rola. Za pitanja se obratite administratoru aplikacije.'),
            (N'BS', N'notifications.user.deleted.title', N'Obavijest o završetku pristupa aplikaciji'),
            (N'BS', N'notifications.user.deleted.body', N'Poštovani/a {fullName}, vaš korisnički račun u Registru povezanih lica je uklonjen. Hvala vam na dosadašnjoj saradnji. Ukoliko vam ponovo zatreba pristup, obratite se administratoru aplikacije.'),
            (N'BS', N'notifications.user.deactivated.title', N'Korisnički račun je deaktiviran'),
            (N'BS', N'notifications.user.deactivated.body', N'Poštovani/a {fullName}, vaš pristup aplikaciji je deaktiviran. Za dodatne informacije ili ponovnu aktivaciju obratite se administratoru aplikacije. Hvala na razumijevanju.'),
            (N'BS', N'notifications.user.reactivated.title', N'Korisnički račun je ponovo aktiviran'),
            (N'BS', N'notifications.user.reactivated.body', N'Poštovani/a {fullName}, vaš račun je ponovo aktiviran. Dobro nam došli nazad!'),
            (N'EN', N'notifications.user.welcome.title', N'Welcome to the Related Parties Register'),
            (N'EN', N'notifications.user.welcome.body', N'Dear {fullName}, welcome! Your account has been created. For help accessing the application, contact its administrator. We wish you every success.'),
            (N'EN', N'notifications.user.roles.title', N'Your application roles have changed'),
            (N'EN', N'notifications.user.roles.body', N'Dear {fullName}, your assigned roles have been updated. Current assigned roles: {roles}. A dash means no additional roles are assigned. Please contact the application administrator with any questions.'),
            (N'EN', N'notifications.user.deleted.title', N'Your application access has ended'),
            (N'EN', N'notifications.user.deleted.body', N'Dear {fullName}, your Related Parties Register account has been removed. Thank you for your cooperation. If you need access again, please contact the application administrator.'),
            (N'EN', N'notifications.user.deactivated.title', N'Your account has been deactivated'),
            (N'EN', N'notifications.user.deactivated.body', N'Dear {fullName}, your application access has been deactivated. Contact the application administrator for details or reactivation. Thank you for your understanding.'),
            (N'EN', N'notifications.user.reactivated.title', N'Your account has been reactivated'),
            (N'EN', N'notifications.user.reactivated.body', N'Dear {fullName}, your account has been reactivated. Welcome back!'),
            (N'DE', N'notifications.user.welcome.title', N'Willkommen im Register verbundener Personen'),
            (N'DE', N'notifications.user.welcome.body', N'Guten Tag {fullName}, herzlich willkommen! Ihr Konto wurde erstellt. Bei Fragen zum Zugang wenden Sie sich bitte an die Anwendungsadministration.'),
            (N'DE', N'notifications.user.roles.title', N'Ihre Anwendungsrollen wurden geändert'),
            (N'DE', N'notifications.user.roles.body', N'Guten Tag {fullName}, Ihre Rollen wurden aktualisiert. Aktuell zugewiesene Rollen: {roles}. Ein Gedankenstrich bedeutet, dass keine zusätzlichen Rollen zugewiesen sind. Bei Fragen wenden Sie sich an die Anwendungsadministration.'),
            (N'DE', N'notifications.user.deleted.title', N'Ende Ihres Anwendungszugangs'),
            (N'DE', N'notifications.user.deleted.body', N'Guten Tag {fullName}, Ihr Konto wurde entfernt. Vielen Dank für die Zusammenarbeit. Falls Sie erneut Zugang benötigen, wenden Sie sich bitte an die Anwendungsadministration.'),
            (N'DE', N'notifications.user.deactivated.title', N'Ihr Konto wurde deaktiviert'),
            (N'DE', N'notifications.user.deactivated.body', N'Guten Tag {fullName}, Ihr Zugang wurde deaktiviert. Für Informationen oder eine Reaktivierung wenden Sie sich bitte an die Anwendungsadministration.'),
            (N'DE', N'notifications.user.reactivated.title', N'Ihr Konto wurde reaktiviert'),
            (N'DE', N'notifications.user.reactivated.body', N'Guten Tag {fullName}, Ihr Konto wurde reaktiviert. Willkommen zurück!');
            INSERT dbo.CODELIST_VALUES (DEFINITION_ID, ID1, ID12, ID13, ID14, ID15, ID16, ID17, CREATED_BY, CREATED_AT)
            SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'User notifications', N'', seed.Label, N'', 'migration', SYSUTCDATETIME()
            FROM @labels seed WHERE NOT EXISTS (
                SELECT 1 FROM dbo.CODELIST_VALUES entry WHERE entry.DEFINITION_ID = @packs
                    AND entry.ID12 = seed.LanguageCode AND entry.ID13 = seed.ResourceKey);
            UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            DROP TRIGGER dbo.TR_ROLES_USER_NOTICES;
            DROP TRIGGER dbo.TR_USER_ROLES_USER_NOTICES;
            DROP TRIGGER dbo.TR_APP_USERS_USER_NOTICES;
            DROP PROCEDURE dbo.StageUserLifecycleNotices;
            DROP PROCEDURE dbo.CaptureUserRoleNotices;
            DROP TABLE dbo.USER_NOTICE_EVENTS;
            DROP TABLE dbo.USER_NOTICE_ROLE_STATE;
            """);
    }
}
