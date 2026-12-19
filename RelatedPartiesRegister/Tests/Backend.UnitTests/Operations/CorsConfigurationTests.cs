using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using RBBH.ConnectedParties.IoC.Extensions.CORS;

namespace UnitTests.Operations;

public sealed class CorsConfigurationTests
{
    [Fact]
    public async Task UnconfiguredOriginsDoNotGrantLocalhostAccess()
    {
        var services = new ServiceCollection();
        services.AddCORSExtension(new ConfigurationBuilder().Build());
        using var provider = services.BuildServiceProvider();
        var policy = await provider.GetRequiredService<ICorsPolicyProvider>()
            .GetPolicyAsync(new DefaultHttpContext(), null);
        Assert.NotNull(policy);
        Assert.Empty(policy.Origins);
    }

    [Fact]
    public async Task ConfiguredOriginsRemainRestrictedToAllowList()
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Cors:AllowedOrigins:0"] = "https://portal.example.test"
        }).Build();
        var services = new ServiceCollection();
        services.AddCORSExtension(config);
        using var provider = services.BuildServiceProvider();
        var policy = await provider.GetRequiredService<ICorsPolicyProvider>()
            .GetPolicyAsync(new DefaultHttpContext(), null);
        Assert.NotNull(policy);
        Assert.Equal(["https://portal.example.test"], policy.Origins);
    }
}
