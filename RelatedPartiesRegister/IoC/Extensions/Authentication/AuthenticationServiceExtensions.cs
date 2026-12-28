using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using RBBH.ConnectedParties.Helpers.Constants;
using System.Security.Claims;

namespace RBBH.ConnectedParties.IoC.Extensions.Authentication
{
    public static class AuthenticationServiceExtensions
    {
        /// <summary>
        /// Registruje Keycloak identitet; aplikacijske role/dozvole dolaze iz baze
        /// kroz RoleClaimsTransformation, nikad iz provider permission/role claimova.
        /// </summary>
        public static IServiceCollection AddAuthenticationExtension(
            this IServiceCollection services,
            IConfiguration configuration,
            IWebHostEnvironment environment)
        {
            ArgumentNullException.ThrowIfNull(services);
            ArgumentNullException.ThrowIfNull(configuration);

            var issuer = configuration["KeycloakSettings:Issuer"];

            var publicIssuer = configuration["KeycloakSettings:PublicIssuer"];
            var clientId = configuration["KeycloakSettings:ClientId"];
            var clientSecret = configuration["KeycloakSettings:ClientSecret"];
            var audience = configuration["KeycloakSettings:Audience"]?.Trim();

            services.AddScoped<IClaimsTransformation, RoleClaimsTransformation>();

            if (string.IsNullOrWhiteSpace(issuer) ||
                string.IsNullOrWhiteSpace(clientId) || string.IsNullOrWhiteSpace(clientSecret))
                throw new InvalidOperationException(
                    "Configure KeycloakSettings:Issuer, KeycloakSettings:ClientId and KeycloakSettings:ClientSecret before starting the API.");

            // HTTP metadata is a local Development exception, not a string-prefix
            // exception for production or hosts such as localhost.attacker.test.
            var localDevelopmentMetadata = environment.IsDevelopment()
                && Uri.TryCreate(issuer, UriKind.Absolute, out var issuerUri)
                && issuerUri.Scheme == Uri.UriSchemeHttp && issuerUri.IsLoopback;

            services
                .AddAuthentication(options =>
                {
                    options.DefaultScheme = "KeycloakSelector";
                    options.DefaultChallengeScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                })
                .AddPolicyScheme("KeycloakSelector", null, options =>
                {
                    options.ForwardDefaultSelector = context =>
                        context.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
                            ? JwtBearerDefaults.AuthenticationScheme
                            : CookieAuthenticationDefaults.AuthenticationScheme;
                })
                .AddCookie(options =>
                {
                    options.ExpireTimeSpan = TimeSpan.FromHours(8);
                    options.SlidingExpiration = false;
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Lax;
                    options.Cookie.SecurePolicy = environment.IsDevelopment()
                        ? CookieSecurePolicy.SameAsRequest
                        : CookieSecurePolicy.Always;
                    options.Events.OnSigningIn = context =>
                    {
                        var now = (context.Options.TimeProvider ?? TimeProvider.System).GetUtcNow();
                        var ceiling = now.AddHours(8);
                        context.Properties.IssuedUtc = now;
                        context.Properties.AllowRefresh = false;
                        if (context.Properties.ExpiresUtc is null || context.Properties.ExpiresUtc > ceiling)
                            context.Properties.ExpiresUtc = ceiling;
                        return Task.CompletedTask;
                    };
                    options.Events.OnValidatePrincipal = async context =>
                    {
                        var now = (context.Options.TimeProvider ?? TimeProvider.System).GetUtcNow();
                        var accessToken = context.Properties.GetTokenValue("access_token");
                        var tokenValid = string.IsNullOrEmpty(accessToken) ||
                            DateTimeOffset.TryParse(context.Properties.GetTokenValue("expires_at"), System.Globalization.CultureInfo.InvariantCulture,
                                System.Globalization.DateTimeStyles.RoundtripKind, out var expires) && now < expires;
                        if (!tokenValid || context.Properties.IssuedUtc is not { } issued || now >= issued.AddHours(8) || issued > now.AddMinutes(1))
                        {
                            context.RejectPrincipal();
                            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                        }
                        context.ShouldRenew = false;
                    };
                    options.Events.OnRedirectToLogin = context =>
                    {
                        context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                        return Task.CompletedTask;
                    };
                })
                .AddJwtBearer(options =>
                {
                    var validIssuers = string.IsNullOrEmpty(publicIssuer)
                        ? new[] { issuer }
                        : new[] { issuer, publicIssuer };

                    options.Authority = issuer;
                    options.RequireHttpsMetadata = !localDevelopmentMetadata;

                    // Data Products-compatible configuration: do not require an API audience
                    // mapper when no dedicated audience is configured. In that mode, bind
                    // the signed Keycloak access token to this application's client (azp).
                    // An explicitly configured API audience retains strict validation.
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidIssuers = validIssuers,

                        ValidateAudience = !string.IsNullOrWhiteSpace(audience),
                        ValidAudience = audience,

                        ValidateIssuerSigningKey = true,
                        RequireSignedTokens = true,
                        RequireExpirationTime = true,
                        ValidateLifetime = true,
                        ClockSkew = TimeSpan.Zero
                    };

                    options.AutomaticRefreshInterval = TimeSpan.FromMinutes(10);
                    options.RefreshInterval = TimeSpan.FromSeconds(10);

                    options.IncludeErrorDetails = false;
                    options.Events = new JwtBearerEvents
                    {
                        OnTokenValidated = context =>
                        {
                            if (string.IsNullOrWhiteSpace(audience) &&
                                (context.SecurityToken is not JsonWebToken token ||
                                 !token.TryGetPayloadValue<string>("azp", out var authorizedParty) ||
                                 !string.Equals(authorizedParty, clientId, StringComparison.Ordinal) ||
                                 !token.TryGetPayloadValue<string>("typ", out var tokenType) ||
                                 !string.Equals(tokenType, "Bearer", StringComparison.Ordinal)))
                            {
                                // No claim values, tokens or provider exception details in logs.
                                var logger = context.HttpContext.RequestServices
                                    .GetRequiredService<ILoggerFactory>().CreateLogger("AuthenticationFailure");
                                logger.LogWarning("Bearer authentication rejected. FailureCode authentication.client_or_token_type_invalid. TraceId {TraceId}",
                                    context.HttpContext.TraceIdentifier);
                                context.Fail("An access token issued to the configured application client is required.");
                            }
                            return Task.CompletedTask;
                        },
                        OnAuthenticationFailed = context =>
                        {
                            // Exception messages can contain token/claim data. Log only
                            // the failure category and a server-controlled trace identifier.
                            var logger = context.HttpContext.RequestServices
                                .GetRequiredService<ILoggerFactory>().CreateLogger("AuthenticationFailure");
                            logger.LogWarning("Bearer authentication failed. FailureType {FailureType}. TraceId {TraceId}",
                                context.Exception.GetType().Name, context.HttpContext.TraceIdentifier);

                            if (context.Exception is SecurityTokenExpiredException)
                                context.Response.Headers.Append("Token-Expired", "true");
                            if (context.Exception is SecurityTokenInvalidSigningKeyException)
                                context.Response.Headers.Append("SigningKey-Invalid", "true");
                            return Task.CompletedTask;
                        }
                    };

                })
                .AddOpenIdConnect("KeycloakOidc", options =>
                {
                    options.Authority = issuer;
                    options.MapInboundClaims = false;
                    options.ClientId = clientId;
                    options.ClientSecret = clientSecret;
                    options.RequireHttpsMetadata = !localDevelopmentMetadata;
                    options.ResponseType = OpenIdConnectResponseType.Code;
                    options.ResponseMode = OpenIdConnectResponseMode.Query;
                    options.PushedAuthorizationBehavior = PushedAuthorizationBehavior.Disable;
                    options.SignInScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                    options.SaveTokens = true;
                    options.GetClaimsFromUserInfoEndpoint = true;
                    options.CorrelationCookie.SameSite = SameSiteMode.Lax;
                    options.NonceCookie.SameSite = SameSiteMode.Lax;
                    options.Scope.Add("roles");
                    options.TokenValidationParameters.NameClaimType = "name";
                    options.TokenValidationParameters.RoleClaimType = ClaimTypes.Role;
                });

            // Resolve framework post-configuration at host startup, so invalid
            // authority/HTTPS options fail before the first protected request.
            services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).ValidateOnStart();
            services.AddOptions<OpenIdConnectOptions>("KeycloakOidc").ValidateOnStart();

            // Application policies consume only current database-owned grants.
            AddApplicationAuthorization(services);

            return services;
        }

        public static IServiceCollection AddApplicationAuthorization(this IServiceCollection services)
        {
            services.AddAuthentication();
                services.AddAuthorization(options =>
            {
                options.DefaultPolicy = new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder()
                    .RequireAuthenticatedUser().RequireRole(ApplicationAccessRoles.Guest).Build();
                options.AddPolicy(ApplicationPolicies.ApplicationAccess, options.DefaultPolicy);
                AddPermissionPolicy(options, ApplicationPolicies.PhysicalPersonsRead, ApplicationPermissions.PhysicalPersonsView);
                AddWritePolicy(options, ApplicationPolicies.PhysicalPersonsWrite, ApplicationPermissions.PhysicalPersonsCreate, ApplicationPermissions.PhysicalPersonsEdit, ApplicationPermissions.PhysicalPersonsDelete);
                AddPermissionPolicy(options, ApplicationPolicies.PhysicalPersonsCreate, ApplicationPermissions.PhysicalPersonsCreate);
                AddPermissionPolicy(options, ApplicationPolicies.PhysicalPersonsEdit, ApplicationPermissions.PhysicalPersonsEdit);
                AddPermissionPolicy(options, ApplicationPolicies.PhysicalPersonsDelete, ApplicationPermissions.PhysicalPersonsDelete);
                AddPermissionPolicy(options, ApplicationPolicies.LegalPersonsRead, ApplicationPermissions.LegalPersonsView);
                AddWritePolicy(options, ApplicationPolicies.LegalPersonsWrite, ApplicationPermissions.LegalPersonsCreate, ApplicationPermissions.LegalPersonsEdit, ApplicationPermissions.LegalPersonsDelete);
                AddPermissionPolicy(options, ApplicationPolicies.LegalPersonsCreate, ApplicationPermissions.LegalPersonsCreate);
                AddPermissionPolicy(options, ApplicationPolicies.LegalPersonsEdit, ApplicationPermissions.LegalPersonsEdit);
                AddPermissionPolicy(options, ApplicationPolicies.LegalPersonsDelete, ApplicationPermissions.LegalPersonsDelete);
                AddPermissionPolicy(options, ApplicationPolicies.CapitalRead, ApplicationPermissions.CapitalView);
                AddWritePolicy(options, ApplicationPolicies.CapitalWrite, ApplicationPermissions.CapitalCreate, ApplicationPermissions.CapitalEdit, ApplicationPermissions.CapitalDelete);
                AddPermissionPolicy(options, ApplicationPolicies.CapitalCreate, ApplicationPermissions.CapitalCreate);
                AddPermissionPolicy(options, ApplicationPolicies.CapitalEdit, ApplicationPermissions.CapitalEdit);
                AddPermissionPolicy(options, ApplicationPolicies.CapitalDelete, ApplicationPermissions.CapitalDelete);
                // Reporting exception approved for this application: reading/downloading
                // is open to effective Guest, including unprovisioned authenticated identities;
                // inactive identities receive no Guest baseline. Generating persists
                // a snapshot and requires the database-owned Kapital/Admin create permission.
                options.AddPolicy(ApplicationPolicies.ReportsRead, policy => policy
                    .RequireAuthenticatedUser()
                    .RequireRole(ApplicationAccessRoles.Guest));
                AddPermissionPolicy(options, ApplicationPolicies.ReportsGenerate, ApplicationPermissions.CapitalCreate);
                AddPermissionPolicy(options, ApplicationPolicies.LimitsRead, ApplicationPermissions.LimitsView);
                AddWritePolicy(options, ApplicationPolicies.LimitsWrite, ApplicationPermissions.LimitsCreate, ApplicationPermissions.LimitsEdit, ApplicationPermissions.LimitsDelete);
                AddPermissionPolicy(options, ApplicationPolicies.LimitsCreate, ApplicationPermissions.LimitsCreate);
                AddPermissionPolicy(options, ApplicationPolicies.LimitsEdit, ApplicationPermissions.LimitsEdit);
                AddPermissionPolicy(options, ApplicationPolicies.LimitsDelete, ApplicationPermissions.LimitsDelete);
                AddPermissionPolicy(options, ApplicationPolicies.CodeListsRead, ApplicationPermissions.CodeListsView);
                AddWritePolicy(options, ApplicationPolicies.PeriodLockRead, ApplicationPermissions.PeriodLockView, ApplicationPermissions.PeriodLockManage);
                AddPermissionPolicy(options, ApplicationPolicies.PeriodLockWrite, ApplicationPermissions.PeriodLockManage);
                AddPermissionPolicy(options, ApplicationPolicies.AdministrationRead, ApplicationPermissions.AdministrationView);
                AddPermissionPolicy(options, ApplicationPolicies.AdministrationWrite, ApplicationPermissions.AdministrationManage);
                AddPermissionPolicy(options, ApplicationPolicies.ReleaseNotesWrite, ApplicationPermissions.ReleaseNotesManage);
            });

            return services;
        }

        private static void AddPermissionPolicy(
            Microsoft.AspNetCore.Authorization.AuthorizationOptions options,
            string name,
            string permission) =>
            options.AddPolicy(name, policy => policy
                .RequireAuthenticatedUser()
                .RequireClaim("permission", permission));

        private static void AddWritePolicy(
            Microsoft.AspNetCore.Authorization.AuthorizationOptions options,
            string name,
            params string[] permissions) =>
            options.AddPolicy(name, policy => policy
                .RequireAuthenticatedUser()
                .RequireAssertion(context => permissions.Any(permission =>
                    context.User.HasClaim("permission", permission))));
    }

}
