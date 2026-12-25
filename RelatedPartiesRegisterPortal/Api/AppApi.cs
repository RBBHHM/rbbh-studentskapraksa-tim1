using RBI.ApiCore;
using RBI.Authentication;
using RBBH.RelatedPartiesRegister.Web.Security;

namespace RBBH.RelatedPartiesRegister.Web.Api;

public static class AppApi
{
    public static Uri? AddAppApi(this IServiceCollection services, IConfiguration configuration,
        IHostEnvironment environment, IdentityConfiguration identity)
    {
        services.AddTransient<ApplicationCultureHandler>();
        services.AddScoped<ProfileRequest>();
        var value = configuration["Apis:BaseUrl"];
        var deployed = !environment.IsDevelopment() ||
            !string.IsNullOrWhiteSpace(configuration["Deployment:Target"]);

        if (string.IsNullOrWhiteSpace(value))
        {
            if (deployed)
                throw new InvalidOperationException("Apis:BaseUrl is required for a deployed portal.");
            RegisterUnavailableClients(services);
            return null;
        }

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            (deployed && (uri.Scheme != Uri.UriSchemeHttps || uri.IsLoopback)) ||
            uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0 ||
            value != value.Trim() || !uri.AbsolutePath.EndsWith('/'))
            throw new InvalidOperationException("Apis:BaseUrl must be an absolute HTTP(S) URL ending in '/', without credentials, query or fragment; HTTPS is required for deployment.");

        if (!identity.Enabled)
        {
            if (deployed)
                throw new InvalidOperationException("Authentication must be configured for a deployed portal.");
            // Local signed-out mode never forwards anonymous requests.
            RegisterUnavailableClients(services);
            return uri;
        }

        Register<IProfileApi, ProfileApi>(services, "Profile", uri);
        Register<IRelatedPersonsApi, RelatedPersonsApi>(services, "RelatedPersons", uri);
        Register<ILegalEntitiesApi, LegalEntitiesApi>(services, "LegalEntities", uri);
        Register<ILimitsApi, LimitsApi>(services, "Limits", uri);
        Register<ICapitalApi, CapitalApi>(services, "Capital", uri);
        Register<IReportsApi, ReportsApi>(services, "Reports", uri, 30);
        Register<IInternalMonthlyReportApi, InternalMonthlyReportApi>(services, "InternalMonthlyReports", uri, 180);
        Register<INotificationsApi, NotificationsApi>(services, "Notifications", uri);
        Register<IAuditApi, AuditApi>(services, "Audit", uri);
        Register<IUsersApi, UsersApi>(services, "Users", uri);
        Register<IPeriodApi, PeriodApi>(services, "Period", uri);
        Register<ICodeListsApi, CodeListsApi>(services, "CodeLists", uri, 30);
        Register<ILocalizationApi, LocalizationApi>(services, "Localization", uri);
        Register<IRoleRequestsApi, RoleRequestsApi>(services, "RoleRequests", uri);
        Register<IRoleCatalogApi, RoleCatalogApi>(services, "RoleCatalog", uri);
        Register<IReleaseNotesApi, ReleaseNotesApi>(services, "ReleaseNotes", uri);
        return uri;
    }

    private static void Register<TClient, TImplementation>(IServiceCollection services, string name,
        Uri baseUrl, int timeoutSeconds = 15)
        where TClient : class
        where TImplementation : class, TClient
    {
        services.AddRbiApiClient<TClient, TImplementation>(name, options =>
        {
            options.BaseUrl = baseUrl;
            options.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        })
        .AddHttpMessageHandler<ApplicationCultureHandler>()
        .AddRbiUserAccessToken()
        // Never carry upstream cookies between users through a pooled handler;
        // only the scoped bearer token authenticates calls via the gateway.
        .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
        {
            AllowAutoRedirect = false,
            UseCookies = false
        });
    }

    private static void RegisterUnavailableClients(IServiceCollection services)
    {
        services.AddScoped<IProfileApi, UnconfiguredProfileApi>();
        services.AddScoped<IRelatedPersonsApi, UnconfiguredRelatedPersonsApi>();
        services.AddScoped<ILegalEntitiesApi, UnconfiguredLegalEntitiesApi>();
        services.AddScoped<ILimitsApi, UnconfiguredLimitsApi>();
        services.AddScoped<ICapitalApi, UnconfiguredCapitalApi>();
        services.AddScoped<IReportsApi, UnconfiguredReportsApi>();
        services.AddScoped<INotificationsApi, UnconfiguredNotificationsApi>();
        services.AddScoped<IAuditApi, UnconfiguredAuditApi>();
        services.AddScoped<IUsersApi, UnconfiguredUsersApi>();
        services.AddScoped<IPeriodApi, UnconfiguredPeriodApi>();
        services.AddScoped<ICodeListsApi, UnconfiguredCodeListsApi>();
        services.AddScoped<ILocalizationApi, UnconfiguredLocalizationApi>();
        services.AddScoped<IRoleRequestsApi, UnconfiguredRoleRequestsApi>();
        services.AddScoped<IRoleCatalogApi, UnconfiguredRoleCatalogApi>();
        services.AddScoped<IReleaseNotesApi, UnconfiguredReleaseNotesApi>();
    }
}
