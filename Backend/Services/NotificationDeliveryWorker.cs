using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.Services;

public sealed class NotificationDeliveryWorker(IServiceScopeFactory scopes, ILogger<NotificationDeliveryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        var nextStagingAttempt = DateTime.UtcNow;
        int? lastStagingError = null;
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                var operation = "initialize";
                try
                {
                    await using var scope = scopes.CreateAsyncScope();
                    var db = scope.ServiceProvider.GetRequiredService<DL.Persistence.ConnectedPartiesDbContext>();
                    if (db.Database.IsSqlServer() && DateTime.UtcNow >= nextStagingAttempt)
                    {
                        operation = "stage-user-lifecycle";
                        try
                        {
                            await db.Database.OpenConnectionAsync(stoppingToken);
                            try
                            {
                                await using var command = db.Database.GetDbConnection().CreateCommand();
                                command.CommandText = "dbo.StageUserLifecycleNotices";
                                command.CommandType = System.Data.CommandType.StoredProcedure;
                                await command.ExecuteNonQueryAsync(stoppingToken);
                            }
                            finally { await db.Database.CloseConnectionAsync(); }
                            lastStagingError = null;
                        }
                        catch (Microsoft.Data.SqlClient.SqlException error)
                        {
                            if (error.Number != lastStagingError)
                            {
                                if (error.Number == 229)
                                    logger.LogError("Lifecycle staging denied by SQL Server (229). Check EXECUTE on dbo.StageUserLifecycleNotices and its dependencies. SqlState {SqlState}. SqlProcedure {SqlProcedure}. SqlLine {SqlLine}. SqlConnectionId {SqlConnectionId}. Queued deliveries continue.",
                                        error.State, error.Procedure, error.LineNumber, error.ClientConnectionId);
                                else
                                    logger.LogWarning("Lifecycle staging failed. SqlNumber {SqlNumber}. Queued deliveries continue.", error.Number);
                                lastStagingError = error.Number;
                            }
                            if (error.Number is 229 or 2812)
                                nextStagingAttempt = DateTime.UtcNow.AddMinutes(5);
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
