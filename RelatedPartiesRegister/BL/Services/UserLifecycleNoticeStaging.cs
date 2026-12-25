using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.BL.Services;

// Stage committed DB-origin account changes into the existing outbox atomically.
internal static class UserLifecycleNoticeStaging
{
    internal static async Task StageAsync(ConnectedPartiesDbContext db, CancellationToken cancellationToken = default)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
            await db.Database.ExecuteSqlRawAsync("""
                DECLARE @lock int;
                EXEC @lock = sys.sp_getapplock @Resource = N'UserLifecycleNoticeStaging',
                    @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 0;
                IF @lock < 0 RETURN;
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
                DROP TABLE #batch;
                """, cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        });
    }
}
