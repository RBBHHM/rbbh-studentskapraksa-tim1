using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Helpers.Constants;

namespace IntegrationTests.Tests.Users;

public sealed class DatabaseUserNotificationSqlTests : RoleRequestFixture
{
    protected override bool UseSql => true;

    [SqlServerFact]
    public async Task DirectSqlLifecycleStagesCommittedNoticesOnceAndRestrictsInboxToAccount()
    {
        const string subject = "direct-sql-user";
        const string email = subject + "@example.test";
        long userId = 0;
        long roleNoticeId = 0;
        // Fixture-created accounts are not part of this scenario.
        await InDatabase(db => db.Database.ExecuteSqlRawAsync("DELETE FROM dbo.USER_NOTICE_EVENTS; DELETE FROM dbo.USER_NOTICE_APP_RECEIPTS;"));
        var firstRole = await Role(ApplicationAccessRoles.LegalPersons);
        var secondRole = await Role(ApplicationAccessRoles.Limits);
        await InDatabase(async db =>
        {
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var transaction = await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT dbo.APP_USERS (ID, KEYCLOAK_ID, LOGIN_CONFIRMED, USERNAME, FIRST_NAME, LAST_NAME,
                        EMAIL, IS_ACTIVE, CREATED_AT, CREATED_BY)
                    VALUES (NEXT VALUE FOR dbo.AppUsersIdSequence, {subject}, 1, {subject}, N'SQL', N'Fixture',
                        {email}, 1, SYSUTCDATETIME(), N'test')
                    """);
                userId = await db.AppUsers.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
                foreach (var roleId in new[] { firstRole, secondRole })
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT dbo.USER_ROLES (ID, USER_ID, ROLE_ID, IS_ACTIVE, CREATED_AT, CREATED_BY)
                        VALUES (NEXT VALUE FOR dbo.UserRolesIdSequence, {userId}, {roleId}, 1, SYSUTCDATETIME(), N'test')
                        """);
                await transaction.CommitAsync();
            });

            await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices");
            await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices");
            var notices = await db.Notifications.AsNoTracking().Include(n => n.Delivery)
                .Where(n => n.RecipientEmail == email).ToListAsync();
            Assert.Equal(2, notices.Count);
            Assert.All(notices, n => Assert.NotNull(n.Delivery));
            Assert.Single(notices, n => n.TitleKey == "notifications.account.welcome.title");
            var roles = Assert.Single(notices, n => n.TitleKey == "notifications.account.roles.assigned.title");
            Assert.Contains(ApplicationAccessRoles.LegalPersons, roles.ParametersJson);
            Assert.Contains(ApplicationAccessRoles.Limits, roles.ParametersJson);
            roleNoticeId = roles.Id;

            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var rollback = await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.USER_ROLES SET IS_ACTIVE = 0 WHERE USER_ID = {userId}");
                await rollback.RollbackAsync();
            });

            // Changes that return to the original role set in one transaction are not notifications.
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var noChange = await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.USER_ROLES SET IS_ACTIVE = 0 WHERE USER_ID = {userId}");
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.USER_ROLES SET IS_ACTIVE = 1 WHERE USER_ID = {userId}");
                await noChange.CommitAsync();
            });
            await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices");
            Assert.Equal(2, await db.Notifications.CountAsync(n => n.RecipientEmail == email));
        });

        using var owner = NewClient(subject);
        var inbox = await owner.GetFromJsonAsync<JsonElement>("/api/notifications");
        Assert.Equal(2, inbox.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await Client.PostAsync($"/api/notifications/{roleNoticeId}/read", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await owner.PostAsync($"/api/notifications/{roleNoticeId}/read", null)).StatusCode);

        await InDatabase(async db =>
        {
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE dbo.USER_ROLES SET IS_ACTIVE = 0 WHERE USER_ID = {userId} AND ROLE_ID = {firstRole}");
            await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices");
            await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                await using var deletion = await db.Database.BeginTransactionAsync();
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.USER_ROLES WHERE USER_ID = {userId}");
                await db.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.APP_USERS WHERE ID = {userId}");
                await deletion.CommitAsync();
            });
            await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices");
            var notices = await db.Notifications.AsNoTracking().Include(n => n.Delivery)
                .Where(n => n.RecipientEmail == email).OrderBy(n => n.Id).ToListAsync();
            Assert.Equal(4, notices.Count);
            Assert.Single(notices, n => n.TitleKey == "notifications.account.roles.assigned.title");
            Assert.Single(notices, n => n.TitleKey == "notifications.account.roles.changed.title");
            var goodbye = Assert.Single(notices, n => n.TitleKey == "notifications.account.deleted.title");
            Assert.Equal("", goodbye.Route);
            Assert.NotNull(goodbye.Delivery);
        });

        await using (var scope = App.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverBatchAsync(default);
        _mail.Verify(mail => mail.SendApplicationNotificationAsync(email, It.IsAny<string>(),
            It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(4));
        var afterDeletion = await owner.GetFromJsonAsync<JsonElement>("/api/notifications");
        Assert.Equal(0, afterDeletion.GetProperty("total").GetInt32());
    }

    [SqlServerFact]
    public async Task UpgradeWithExistingRolelessAccountAndRemoveLastRoleUsesEmptyJson()
    {
        const string subject = "roleless-upgrade";
        const string email = subject + "@example.test";
        var role = await Role(ApplicationAccessRoles.LegalPersons);
        await InDatabase(async db =>
        {
            // Reproduce an upgrade from the schema immediately before SQL notice capture.
            var migrator = db.GetService<IMigrator>();
            await migrator.MigrateAsync("20261129203000_AddUserAccountNotices");
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.APP_USERS (ID, KEYCLOAK_ID, LOGIN_CONFIRMED, USERNAME, FIRST_NAME, LAST_NAME,
                    EMAIL, IS_ACTIVE, CREATED_AT, CREATED_BY)
                VALUES (NEXT VALUE FOR dbo.AppUsersIdSequence, {subject}, 1, {subject}, N'SQL', N'Fixture',
                    {email}, 1, SYSUTCDATETIME(), N'test')
                """);
            var userId = await db.AppUsers.Where(u => u.Email == email).Select(u => u.Id).SingleAsync();
            await migrator.MigrateAsync();

            async Task<string> RoleJson() => await db.Database.SqlQuery<string>(
                $"SELECT ROLE_JSON AS [Value] FROM dbo.USER_NOTICE_ROLE_STATE WHERE USER_ID = {userId}").SingleAsync();
            Assert.Equal("[]", await RoleJson());
            await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices");
            Assert.False(await db.Notifications.AnyAsync(n => n.RecipientEmail == email));

            await db.Database.ExecuteSqlInterpolatedAsync($"""
                INSERT dbo.USER_ROLES (ID, USER_ID, ROLE_ID, IS_ACTIVE, CREATED_AT, CREATED_BY)
                VALUES (NEXT VALUE FOR dbo.UserRolesIdSequence, {userId}, {role}, 1, SYSUTCDATETIME(), N'test')
                """);
            Assert.NotEqual("[]", await RoleJson());
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE dbo.USER_ROLES WHERE USER_ID = {userId}");
            Assert.Equal("[]", await RoleJson());
            await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices");
            await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices");

            var notices = await db.Notifications.Where(n => n.RecipientEmail == email).ToListAsync();
            Assert.Equal(2, notices.Count);
            Assert.Single(notices, n => n.TitleKey == "notifications.account.roles.assigned.title");
            Assert.Single(notices, n => n.TitleKey == "notifications.account.roles.removed.title");
        });
    }
}
