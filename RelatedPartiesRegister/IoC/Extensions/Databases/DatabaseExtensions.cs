using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Helpers.Utils;
using Microsoft.EntityFrameworkCore;

namespace RBBH.ConnectedParties.IoC.Extensions.Databases
{
    public static class DatabaseExtensions
    {
        public static IServiceCollection AddDatabaseExtension(
        this IServiceCollection services,
        IConfiguration configuration
        )
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            var configured = ConnectionHelper.IsConfigured(configuration);
            var normalized = configuration.GetValue<bool>("Database:UseNormalizedRegistry");
            if (normalized && !configured)
                throw new InvalidOperationException("Normalized registry requires an explicitly configured SQL Server database.");
            if (!configured)
                throw new InvalidOperationException(
                    "SQL Server nije konfigurisan. Postavite Database__ServerName i Database__Name.");
            var connectionString = ConnectionHelper.BuildConnection(configuration);
                
            services.AddDbContext<ConnectedPartiesDbContext>(options =>
            {
                options.UseSqlServer(
                    connectionString,
                    sql => sql.EnableRetryOnFailure(3, TimeSpan.FromSeconds(5), null));
            });

            if (normalized)
                services.AddScoped<ConnectedPartiesDbContext>(provider =>
                    new RegistryCompatibilityDbContext(provider.GetRequiredService<DbContextOptions<ConnectedPartiesDbContext>>()));

            return services;
        }
    }

}
