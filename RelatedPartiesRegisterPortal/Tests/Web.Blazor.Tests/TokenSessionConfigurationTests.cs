using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using RBI.Authentication;
using RBBH.RelatedPartiesRegister.Web.Security;

namespace Web.Blazor.Tests;

public sealed class TokenSessionConfigurationTests
{
    private static IConfiguration Settings(string? mode, string? target = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["AuthenticationSession:Mode"] = mode,
            ["Deployment:Target"] = target,
            ["Authentication:Authority"] = "https://identity.example.test/realms/fixture",
            ["Authentication:ClientId"] = "fixture-client",
            ["Authentication:ClientSecret"] = "synthetic-test-secret"
        }).Build();

    private static IHostEnvironment Host(string name) =>
        Mock.Of<IHostEnvironment>(environment => environment.EnvironmentName == name);

    [Theory]
    [InlineData("Development", null, null)]
    [InlineData("Development", "UAT", "SingleWorker")]
    [InlineData("Production", "PROD", "SingleWorker")]
    public async Task ConfiguredHostRegistersProcessLocalCacheBeforeOidc(
        string environment, string? target, string? mode)
    {
        var host = Host(environment);
        var settings = Settings(mode, target);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(host);
        services.AddApplicationTokenSessions(settings, host);
        services.AddRbiAuthentication(settings);

        await using var provider = services.BuildServiceProvider();
        var cache = provider.GetRequiredService<IDistributedCache>();
        await cache.SetStringAsync("fixture", "value");
        Assert.Equal("value", await cache.GetStringAsync("fixture"));
        Assert.Equal($"RBBH.RelatedPartiesRegisterPortal:{target ?? environment}",
            provider.GetRequiredService<IOptions<DataProtectionOptions>>().Value.ApplicationDiscriminator);
        var cookie = provider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get("RBI.Cookie");
        Assert.False(cookie.SlidingExpiration);
        Assert.Equal(TimeSpan.FromHours(8), cookie.ExpireTimeSpan);
        var oidc = provider.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("RBI.OpenIdConnect");
        Assert.False(oidc.SaveTokens); // Never copy the reference project's token-in-cookie design.
        Assert.True(oidc.UsePkce);
    }

    [Theory]
    [InlineData("Production", "PROD", null)]
    [InlineData("Development", "UAT", null)]
    [InlineData("Production", null, "Shared")]
    [InlineData("Development", null, "Typo")]
    public void DeploymentCannotSilentlyFallBackToMemory(string environment, string? target, string? mode)
    {
        Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddApplicationTokenSessions(Settings(mode, target), Host(environment)));
    }

    [Fact]
    public async Task ProcessRestartDoesNotRetainTokenSessions()
    {
        var host = Host("Production");
        var settings = Settings("SingleWorker", "PROD");
        ServiceProvider Build()
        {
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddApplicationTokenSessions(settings, host);
            return services.BuildServiceProvider();
        }

        await using (var first = Build())
            await first.GetRequiredService<IDistributedCache>().SetStringAsync("fixture", "value");

        await using var restarted = Build();
        Assert.Null(await restarted.GetRequiredService<IDistributedCache>().GetStringAsync("fixture"));
    }
}
