using System.IO.Compression;
using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Exceptions;

namespace RBBH.ConnectedParties.Services;

internal sealed class DeploymentReleaseWorker(IConfiguration configuration, IHostEnvironment environment,
    IServiceScopeFactory scopes, ILogger<DeploymentReleaseWorker> logger) : BackgroundService
{
    private const int MaximumJsonBytes = 8 * 1024 * 1024;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var payload = configuration["ReleaseNotes:DeploymentPayload"];
        if (string.IsNullOrEmpty(payload)) return;

        RegisterTrackedRelease? release;
        try
        {
            release = ReadPayload(payload);
        }
        catch (Exception error) when (error is FormatException or InvalidDataException or JsonException)
        {
            logger.LogError("Deployment release metadata is invalid. FailureType {FailureType}", error.GetType().Name);
            return;
        }

        var expectedEnvironment = environment.IsProduction() ? "prod" : environment.IsEnvironment("UAT") ? "uat" : null;
        if (release is null || expectedEnvironment is null || release.Environment != expectedEnvironment)
        {
            logger.LogError("Deployment release metadata does not match the API environment.");
            return;
        }

        for (var attempt = 1; attempt <= 6 && !stoppingToken.IsCancellationRequested; attempt++)
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var service = scope.ServiceProvider.GetRequiredService<TrackedReleaseService>();
                var created = await service.RegisterAsync(release, stoppingToken);
                logger.LogInformation("Deployment release processed. Environment {Environment}. Version {Version}. Created {Created}",
                    release.Environment, release.Version, created);
                return;
            }
            catch (BusinessRuleException error)
            {
                logger.LogError("Deployment release registration rejected. FailureCode {FailureCode}", error.Code);
                return;
            }
            catch (Exception error) when (error is SqlException or DbUpdateException or TimeoutException or InvalidOperationException)
            {
                logger.LogWarning("Deployment release registration failed. Attempt {Attempt}. FailureType {FailureType}",
                    attempt, error.GetType().Name);
                if (attempt < 6)
                    await Task.Delay(TimeSpan.FromSeconds(10), stoppingToken);
            }
        }
        if (!stoppingToken.IsCancellationRequested)
            logger.LogError("Deployment release registration exhausted its retries.");
    }

    private static RegisterTrackedRelease? ReadPayload(string payload)
    {
        if (payload.Length > 96 * 1024) throw new InvalidDataException("Release metadata is too large.");
        using var encoded = new MemoryStream(Convert.FromBase64String(payload));
        using var gzip = new GZipStream(encoded, CompressionMode.Decompress);
        using var json = new MemoryStream();
        var buffer = new byte[8192];
        int read;
        while ((read = gzip.Read(buffer)) > 0)
        {
            if (json.Length + read > MaximumJsonBytes) throw new InvalidDataException("Release metadata is too large.");
            json.Write(buffer, 0, read);
        }
        json.Position = 0;
        return JsonSerializer.Deserialize<RegisterTrackedRelease>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }
}
