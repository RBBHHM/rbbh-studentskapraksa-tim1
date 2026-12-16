using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using RBI.Authentication;
using RBBH.RelatedPartiesRegister.Web.Api;
using RBBH.RelatedPartiesRegister.Web.Security;

namespace Web.Blazor.Tests;

public sealed class GatewayConfigurationTests
{
    private static IConfiguration Settings(string? baseUrl, string? target = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Apis:BaseUrl"] = baseUrl,
            ["Deployment:Target"] = target,
            ["Authentication:Authority"] = "https://identity.example.test/realms/fixture",
            ["Authentication:ClientId"] = "fixture-client",
            ["Authentication:ClientSecret"] = "synthetic-test-secret"
        }).Build();

    private static IHostEnvironment Environment(string name) =>
        Mock.Of<IHostEnvironment>(environment => environment.EnvironmentName == name);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://gateway.example.test/")]
    [InlineData("https://localhost:5000/")]
    [InlineData("https://gateway.example.test/service")]
    [InlineData("https://gateway.example.test/service/?key=value")]
    [InlineData("https://user:pass@gateway.example.test/service/")]
    public void DeploymentRejectsIncompleteOrUnsafeGatewayAddresses(string? url)
    {
        Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAppApi(Settings(url), Environment("Production"), new(true)));
        Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAppApi(Settings(url, "UAT"), Environment("Development"), new(true)));
    }

    [Fact]
    public void DeployedGatewayCannotRunWithoutIdentity()
    {
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAppApi(
            Settings("https://gateway.example.test/service/", "UAT"), Environment("Development"), new(false)));
    }

    [Fact]
    public async Task ConfiguredProfileClientPreservesGatewayPrefixAndForwardsUserBearer()
    {
        var settings = Settings("https://gateway.example.test/related-parties/");
        var environment = Environment("Development");
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(environment);
        services.AddSingleton<IConfiguration>(settings);
        services.AddDistributedMemoryCache();
        services.AddRbiAuthentication(settings);
        services.AddSingleton<IDataProtectionProvider>(new EphemeralDataProtectionProvider());
        services.AddScoped<AuthenticationStateProvider>(_ => new FixtureAuthenticationState());
        services.AddAppApi(settings, environment, new(true));

        var capture = new CaptureHandler();
        services.AddHttpClient("RBI.ApiCore:Profile")
            .ConfigurePrimaryHttpMessageHandler(() => capture);

        await using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<IDistributedCache>();
        var protector = provider.GetRequiredService<IDataProtectionProvider>()
            .CreateProtector("RBI.Authentication.TokenSession.v1");
        var now = DateTimeOffset.UtcNow;
        // Synthetic token session only; no real identity provider or live gateway.
        var payload = JsonSerializer.SerializeToUtf8Bytes(new
        {
            AccessToken = "fixture-access-token",
            RefreshToken = "fixture-refresh-token",
            IdToken = "fixture-id-token",
            AccessTokenExpiresAt = now.AddMinutes(15),
            SessionExpiresAt = now.AddHours(1)
        });
        await cache.SetAsync("rbi:authentication:session:fixture", protector.Protect(payload),
            new DistributedCacheEntryOptions { AbsoluteExpiration = now.AddHours(1) });

        await using var scope = provider.CreateAsyncScope();
        var profile = await scope.ServiceProvider.GetRequiredService<IProfileApi>().GetAsync();
        Assert.Equal("fixture-user", profile.UserId);
        Assert.Equal("https://gateway.example.test/related-parties/api/auth/profile", capture.Url?.AbsoluteUri);
        Assert.Equal(new AuthenticationHeaderValue("Bearer", "fixture-access-token"), capture.Authorization);
    }

    [Fact]
    public void AllNamedClientsShareTheConfiguredBaseAddressAndExistingTimeouts()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var settings = Settings("https://gateway.example.test/service/");
        services.AddSingleton<IConfiguration>(settings);
        services.AddAppApi(settings, Environment("Production"), new(true));
        using var provider = services.BuildServiceProvider();
        var factory = provider.GetRequiredService<IHttpClientFactory>();
        string[] names = ["Profile", "RelatedPersons", "LegalEntities", "Limits", "Capital", "Reports",
            "Notifications", "Audit", "Users", "Period", "CodeLists", "Localization", "RoleRequests",
            "RoleCatalog", "ReleaseNotes"];
        foreach (var name in names)
        {
            using var client = factory.CreateClient($"RBI.ApiCore:{name}");
            Assert.Equal("https://gateway.example.test/service/", client.BaseAddress?.AbsoluteUri);
            Assert.Equal(TimeSpan.FromSeconds(name is "Reports" or "CodeLists" ? 30 : 15), client.Timeout);
        }
    }

    private sealed class FixtureAuthenticationState : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() =>
            Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("rbi:session_id", "fixture")], "fixture"))));
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public Uri? Url { get; private set; }
        public AuthenticationHeaderValue? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Url = request.RequestUri;
            Authorization = request.Headers.Authorization;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"userId":"fixture-user","roles":[],"permissions":[]}""",
                    System.Text.Encoding.UTF8, "application/json")
            });
        }
    }
}
