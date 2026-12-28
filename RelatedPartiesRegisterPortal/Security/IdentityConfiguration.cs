namespace RBBH.RelatedPartiesRegister.Web.Security;

public sealed record IdentityConfiguration(bool Enabled)
{
    public static IdentityConfiguration Resolve(IConfiguration configuration, IHostEnvironment environment)
    {
        var values = new[] { "Authority", "ClientId", "ClientSecret" }
            .Select(key => configuration[$"Authentication:{key}"]).ToArray();
        var target = configuration["Deployment:Target"];
        if (!string.IsNullOrWhiteSpace(target) &&
            (target is not ("UAT" or "PROD") ||
             (target == "PROD" && !environment.IsProduction()) ||
             (target == "UAT" && !environment.IsDevelopment() && !environment.IsEnvironment("UAT"))))
            throw new InvalidOperationException("Deployment:Target does not match the IIS runtime environment.");
        var deployed = !environment.IsDevelopment() || !string.IsNullOrWhiteSpace(target);
        if (values.All(string.IsNullOrWhiteSpace))
        {
            if (deployed)
                throw new InvalidOperationException("Configure application authentication outside Development.");
            return new(false);
        }
        if (deployed && (!Uri.TryCreate(values[0], UriKind.Absolute, out var authority) ||
            authority.Scheme != Uri.UriSchemeHttps || authority.IsLoopback ||
            authority.UserInfo.Length != 0 || authority.Query.Length != 0 || authority.Fragment.Length != 0 ||
            values.Any(string.IsNullOrWhiteSpace)))
            throw new InvalidOperationException("A deployed portal requires a complete HTTPS Keycloak configuration.");
        if (!string.IsNullOrWhiteSpace(target))
        {
            var hosts = (configuration["AllowedHosts"] ?? "").Split(';',
                StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            if (hosts.Length == 0 || hosts.Any(host =>
                Uri.CheckHostName(host) != UriHostNameType.Dns || !host.Contains('.') ||
                host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("A deployed portal requires explicit IIS DNS hostnames in AllowedHosts.");
        }
        // Partial local settings fail in platform validation, never silently downgrade.
        return new(true);
    }
}
