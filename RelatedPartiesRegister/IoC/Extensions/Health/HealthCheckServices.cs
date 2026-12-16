using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace RBBH.ConnectedParties.IoC.Extensions.Health
{
    public static class HealthCheckServices
    {
        public static IServiceCollection AddSelftHealthCheck(this IServiceCollection services)
        {
            services.AddHealthChecks()
                .AddCheck("self", () => HealthCheckResult.Healthy("Service is alive"));

            return services;
        }
    }
}
