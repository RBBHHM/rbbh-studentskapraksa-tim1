using Serilog;
using Serilog.Sinks.SystemConsole.Themes;
using Serilog.Events;

namespace RBBH.ConnectedParties.IoC.Extensions.Logging
{
    public static class SerilogExtensions
    {
        public static IHostBuilder AddSerilogExtension(this IHostBuilder hostBuilder)
        {
            ArgumentNullException.ThrowIfNull(hostBuilder);

            // Hijack project to use Serilog instead of the default Microsoft ILogger
            // This means Serilog will be used for all logs (including those on startup)
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Warning()
                .WriteTo.Console(theme:AnsiConsoleTheme.Code)
                .CreateLogger();

            return hostBuilder.UseSerilog(
                (context, options) =>
                    options
                        .ReadFrom.Configuration(context.Configuration)
                        // Keep the application's existing warning-level policy; specific
                        // configured categories such as EF Core retain their overrides.
                        .MinimumLevel.Is(LogEventLevel.Warning)
                        .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                        .MinimumLevel.Override("Microsoft.AspNetCore", LogEventLevel.Warning)
                        .MinimumLevel.Override("System", LogEventLevel.Warning)
                        .MinimumLevel.Override("RBBH.ConnectedParties.API.Controllers.ReleaseNotesController", LogEventLevel.Information)
                        .MinimumLevel.Override("RBBH.ConnectedParties.Services.DeploymentReleaseWorker", LogEventLevel.Information)
                        .Enrich.FromLogContext()
                        .Enrich.With(new HeaderEnricher(new HttpContextAccessor()))
            );
        }
    }
}
