using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Api.Migrations;

[DbContext(typeof(ConnectedPartiesDbContext))]
[Migration("20261129203000_AddUserAccountNotices")]
public sealed class AddUserAccountNotices : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<long>("RECIPIENT_APP_USER_ID", "NOTIFICATIONS", type: "bigint", nullable: true);
        migrationBuilder.CreateIndex("IX_NOTIFICATIONS_APP_USER_CREATED_AT", "NOTIFICATIONS",
            new[] { "RECIPIENT_APP_USER_ID", "CREATED_AT" });

        migrationBuilder.Sql("""
            DECLARE @packs bigint = (SELECT ID FROM dbo.CODELIST_DEFINITIONS WHERE NAME = 'LANGUAGE_PACKS');
            INSERT dbo.CODELIST_VALUES (DEFINITION_ID, IS_ACTIVE, ID12, ID13, ID14, ID16, CREATED_BY, CREATED_AT)
            SELECT @packs, 1, seed.LanguageCode, seed.ResourceKey, N'Notifications', seed.Label, 'migration', SYSUTCDATETIME()
            FROM (VALUES
                (N'BS', N'mail.account.badge', N'Korisnički račun'),
                (N'BS', N'mail.account.action', N'Otvori moj profil'),
                (N'BS', N'notifications.account.welcome.title', N'Dobro došli u Registar povezanih lica'),
                (N'BS', N'notifications.account.welcome.body', N'Pozdrav, {name}! Vaš korisnički račun je evidentiran u Registru povezanih lica. Hvala vam što ste dio tima. O dodijeljenim rolama obavijestit ćemo vas zasebno. Za pomoć pri prijavi možete se obratiti administratoru aplikacije.'),
                (N'BS', N'notifications.account.roles.assigned.title', N'Dodijeljene role u Registru'),
                (N'BS', N'notifications.account.roles.assigned.body', N'Pozdrav, {name}! U Registru su vam dodijeljene sljedeće role: {roles}. Hvala vam na saradnji. Dodijeljene role možete pregledati na svom profilu.'),
                (N'BS', N'notifications.account.roles.changed.title', N'Promjena dodijeljenih rola'),
                (N'BS', N'notifications.account.roles.changed.body', N'Pozdrav, {name}! Vaše role u Registru su ažurirane. Trenutno su vam dodijeljene: {roles}. Hvala vam na saradnji. Ako imate pitanja o promjeni, obratite se administratoru aplikacije.'),
                (N'BS', N'notifications.account.roles.removed.title', N'Ažurirane role u Registru'),
                (N'BS', N'notifications.account.roles.removed.body', N'Pozdrav, {name}! Trenutno nemate posebno dodijeljenih rola u Registru. Hvala vam na dosadašnjem angažmanu. Ako vam je za rad potreban dodatni pristup, obratite se administratoru aplikacije.'),
                (N'BS', N'notifications.account.deactivated.title', N'Pristup Registru je deaktiviran'),
                (N'BS', N'notifications.account.deactivated.body', N'Pozdrav, {name}! Vaš pristup Registru je trenutno deaktiviran. Hvala vam na dosadašnjoj saradnji. Ako očekujete da vam je pristup još potreban, obratite se administratoru aplikacije.'),
                (N'BS', N'notifications.account.reactivated.title', N'Pristup Registru je ponovo aktiviran'),
                (N'BS', N'notifications.account.reactivated.body', N'Pozdrav, {name}! Vaš pristup Registru je ponovo aktiviran. Drago nam je da nastavljamo saradnju. Svoje role možete pregledati na profilu nakon prijave.'),
                (N'BS', N'notifications.account.deleted.title', N'Obavijest o uklanjanju računa iz Registra'),
                (N'BS', N'notifications.account.deleted.body', N'Pozdrav, {name}! Vaš korisnički račun je uklonjen iz Registra povezanih lica. Hvala vam na vremenu, doprinosu i dosadašnjoj saradnji. Ako imate pitanja ili vam ponovo zatreba pristup, slobodno se obratite administratoru aplikacije.'),
                (N'EN', N'mail.account.badge', N'User account'),
                (N'EN', N'mail.account.action', N'Open my profile'),
                (N'EN', N'notifications.account.welcome.title', N'Welcome to the Related Parties Register'),
                (N'EN', N'notifications.account.welcome.body', N'Hello, {name}! Your account has been registered in the Related Parties Register. Thank you for being part of the team. We will let you know about assigned roles separately. Please contact the application administrator if you need help signing in.'),
                (N'EN', N'notifications.account.roles.assigned.title', N'Roles assigned in the Register'),
                (N'EN', N'notifications.account.roles.assigned.body', N'Hello, {name}! You have been assigned the following roles in the Register: {roles}. Thank you for your cooperation. You can review your assigned roles in your profile.'),
                (N'EN', N'notifications.account.roles.changed.title', N'Change to assigned roles'),
                (N'EN', N'notifications.account.roles.changed.body', N'Hello, {name}! Your roles in the Register have been updated. Your current assigned roles are: {roles}. Thank you for your cooperation. If you have questions about this change, please contact the application administrator.'),
                (N'EN', N'notifications.account.roles.removed.title', N'Register roles updated'),
                (N'EN', N'notifications.account.roles.removed.body', N'Hello, {name}! You currently have no specifically assigned roles in the Register. Thank you for your work so far. If you need additional access, please contact the application administrator.'),
                (N'EN', N'notifications.account.deactivated.title', N'Your Register access has been deactivated'),
                (N'EN', N'notifications.account.deactivated.body', N'Hello, {name}! Your access to the Register is currently deactivated. Thank you for your cooperation. If you believe you still need access, please contact the application administrator.'),
                (N'EN', N'notifications.account.reactivated.title', N'Your Register access has been reactivated'),
                (N'EN', N'notifications.account.reactivated.body', N'Hello, {name}! Your access to the Register has been reactivated. We are glad to continue working with you. You can review your roles in your profile after signing in.'),
                (N'EN', N'notifications.account.deleted.title', N'Notice about removal of your Register account'),
                (N'EN', N'notifications.account.deleted.body', N'Hello, {name}! Your account has been removed from the Related Parties Register. Thank you for your time, your contribution, and your cooperation. If you have questions or need access again, please contact the application administrator.'),
                (N'DE', N'mail.account.badge', N'Benutzerkonto'),
                (N'DE', N'mail.account.action', N'Mein Profil öffnen'),
                (N'DE', N'notifications.account.welcome.title', N'Willkommen im Register verbundener Personen'),
                (N'DE', N'notifications.account.welcome.body', N'Guten Tag, {name}! Ihr Konto wurde im Register verbundener Personen registriert. Vielen Dank, dass Sie Teil des Teams sind. Über zugewiesene Rollen informieren wir Sie gesondert. Bei Fragen zur Anmeldung wenden Sie sich bitte an die Anwendungsadministration.'),
                (N'DE', N'notifications.account.roles.assigned.title', N'Rollenzuweisung im Register'),
                (N'DE', N'notifications.account.roles.assigned.body', N'Guten Tag, {name}! Ihnen wurden im Register folgende Rollen zugewiesen: {roles}. Vielen Dank für Ihre Zusammenarbeit. Ihre Rollen finden Sie in Ihrem Profil.'),
                (N'DE', N'notifications.account.roles.changed.title', N'Änderung Ihrer Rollen'),
                (N'DE', N'notifications.account.roles.changed.body', N'Guten Tag, {name}! Ihre Rollen im Register wurden aktualisiert. Ihnen sind jetzt folgende Rollen zugewiesen: {roles}. Vielen Dank für Ihre Zusammenarbeit. Bei Fragen wenden Sie sich bitte an die Anwendungsadministration.'),
                (N'DE', N'notifications.account.roles.removed.title', N'Rollen im Register aktualisiert'),
                (N'DE', N'notifications.account.roles.removed.body', N'Guten Tag, {name}! Ihnen sind derzeit keine individuellen Rollen im Register zugewiesen. Vielen Dank für Ihr bisheriges Engagement. Bei Bedarf an zusätzlichem Zugriff wenden Sie sich bitte an die Anwendungsadministration.'),
                (N'DE', N'notifications.account.deactivated.title', N'Ihr Zugriff auf das Register wurde deaktiviert'),
                (N'DE', N'notifications.account.deactivated.body', N'Guten Tag, {name}! Ihr Zugriff auf das Register ist derzeit deaktiviert. Vielen Dank für Ihre Zusammenarbeit. Sollten Sie den Zugriff weiterhin benötigen, wenden Sie sich bitte an die Anwendungsadministration.'),
                (N'DE', N'notifications.account.reactivated.title', N'Ihr Zugriff auf das Register wurde reaktiviert'),
                (N'DE', N'notifications.account.reactivated.body', N'Guten Tag, {name}! Ihr Zugriff auf das Register wurde reaktiviert. Wir freuen uns auf die weitere Zusammenarbeit. Nach der Anmeldung können Sie Ihre Rollen in Ihrem Profil einsehen.'),
                (N'DE', N'notifications.account.deleted.title', N'Mitteilung zur Entfernung Ihres Registerkontos'),
                (N'DE', N'notifications.account.deleted.body', N'Guten Tag, {name}! Ihr Konto wurde aus dem Register verbundener Personen entfernt. Vielen Dank für Ihre Zeit, Ihren Beitrag und Ihre Zusammenarbeit. Bei Fragen oder erneutem Zugriffsbedarf wenden Sie sich bitte an die Anwendungsadministration.')
            ) AS seed(LanguageCode, ResourceKey, Label)
            WHERE @packs IS NOT NULL AND NOT EXISTS (
                SELECT 1 FROM dbo.CODELIST_VALUES AS item
                WHERE item.DEFINITION_ID = @packs
                  AND item.ID12 = seed.LanguageCode COLLATE Latin1_General_100_CI_AS
                  AND item.ID13 = seed.ResourceKey COLLATE Latin1_General_100_CI_AS);
            IF @@ROWCOUNT > 0
                UPDATE dbo.CODELIST_DEFINITIONS SET MODIFIED_AT = SYSUTCDATETIME() WHERE ID = @packs;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex("IX_NOTIFICATIONS_APP_USER_CREATED_AT", "NOTIFICATIONS");
        migrationBuilder.DropColumn("RECIPIENT_APP_USER_ID", "NOTIFICATIONS");
    }
}
