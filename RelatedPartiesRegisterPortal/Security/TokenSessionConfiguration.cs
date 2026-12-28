using Microsoft.AspNetCore.DataProtection;

namespace RBBH.RelatedPartiesRegister.Web.Security;

/// <summary>
/// Application-owned session deployment contract. A single IIS worker is the
/// approved topology for this portal; tokens remain encrypted server-side.
/// Memory sessions never survive an app-pool recycle or cross worker boundaries.
/// </summary>
public static class TokenSessionConfiguration
{
    public static IServiceCollection AddApplicationTokenSessions(this IServiceCollection services,
        IConfiguration configuration, IHostEnvironment environment)
    {
        var target = configuration["Deployment:Target"];
        var mode = configuration["AuthenticationSession:Mode"];
        var deployed = !environment.IsDevelopment() || !string.IsNullOrWhiteSpace(target);

        // A deliberate deployment choice, not a silent Development fallback.
        // Multi-worker hosting requires a separate, approved shared provider
        // and refresh-coordination design; do not enable this mode there.
        if ((!string.IsNullOrWhiteSpace(mode) && mode != "SingleWorker") ||
            (deployed && mode != "SingleWorker"))
            throw new InvalidOperationException(
                "Configure AuthenticationSession:Mode=SingleWorker only for an approved single-worker deployment.");

        services.AddDistributedMemoryCache();
        // IIS owns persisted key-ring provisioning (app-pool identity/profile or
        // admin-provisioned registry). Isolate local, UAT and PROD protectors.
        // Do not persist access/refresh tokens in files, cookies or the key ring.
        var applicationTarget = string.IsNullOrWhiteSpace(target) ? environment.EnvironmentName : target;
        services.AddDataProtection()
            .SetApplicationName($"RBBH.RelatedPartiesRegisterPortal:{applicationTarget}");

        return services;
    }
}
