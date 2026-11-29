using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.BL.Services;

namespace RBBH.ConnectedParties.Services;

public sealed class NotificationDeliveryWorker(IServiceScopeFactory scopes, ILogger<NotificationDeliveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<DL.Persistence.ConnectedPartiesDbContext>();
                    if (db.Database.IsSqlServer())
                        await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices", stoppingToken);
                    await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverBatchAsync(stoppingToken);
                    await new HrRelationshipNotices(db).StageExpiredAsync(DateTime.UtcNow.Date, stoppingToken);
                    var backlog = await BackgroundOperationsMetrics.ObserveBacklog(db, stoppingToken);
                    if (backlog.Exhausted > 0)
                        logger.LogWarning("Notification retry budget exhausted. Count {Count}", backlog.Exhausted);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                { logger.LogWarning("Notification batch failed. FailureType {FailureType}", error.GetType().Name); }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
