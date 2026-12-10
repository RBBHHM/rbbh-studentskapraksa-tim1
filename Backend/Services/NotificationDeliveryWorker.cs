using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Exceptions;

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
                var operation = "initialize";
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<DL.Persistence.ConnectedPartiesDbContext>();
                    if (db.Database.IsSqlServer())
                    {
                        operation = "stage-user-lifecycle";
                        try { await db.Database.ExecuteSqlRawAsync("EXEC dbo.StageUserLifecycleNotices", stoppingToken); }
                        catch (Microsoft.Data.SqlClient.SqlException error)
                        {
                            // A staging failure must not block already committed deliveries.
                            logger.LogWarning("User lifecycle notice staging failed. SqlNumber {SqlNumber}; queued deliveries will still be processed.", error.Number);
                        }
                    }
                    operation = "deliver-notifications";
                    await scope.ServiceProvider.GetRequiredService<NotificationDispatcher>().DeliverBatchAsync(stoppingToken);
                    operation = "stage-expired-relationships";
                    await new HrRelationshipNotices(db).StageExpiredAsync(DateTime.UtcNow.Date, stoppingToken);
                    operation = "observe-backlog";
                    var backlog = await BackgroundOperationsMetrics.ObserveBacklog(db, stoppingToken);
                    if (backlog.Exhausted > 0)
                        logger.LogWarning("Notification retry budget exhausted. Count {Count}", backlog.Exhausted);
                }
                catch (Exception error) when (error is not OperationCanceledException)
                {
                    var failure = SafeFailureDiagnostics.From(error);
                    logger.LogError("Notification worker failed at {Operation}. FailureCode {FailureCode}. FailureType {FailureType}. FailureSource {FailureSource}. SqlNumber {SqlNumber}",
                        operation, failure.Code, failure.Type, failure.Source, failure.SqlNumber);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
