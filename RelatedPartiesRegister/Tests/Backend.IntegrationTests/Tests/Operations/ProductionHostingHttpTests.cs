using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using RBBH.ConnectedParties.IoC.Extensions.Health;

namespace IntegrationTests.Tests.Operations;

public sealed class ProductionHostingHttpTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnonymousHealthKeepsProcessLiveDuringDependencyOutageWithoutLeakingDetails(bool dependencyAvailable)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication();
        builder.Services.AddAuthorization(options => options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
        builder.Services.AddSelftHealthCheck();
        builder.Services.AddHealthChecks().AddCheck("critical", () => dependencyAvailable
            ? HealthCheckResult.Healthy("internal-only dependency detail")
            : HealthCheckResult.Unhealthy("internal-only dependency detail", new Exception("internal-only exception")), tags: ["ready"]);
        await using var app = builder.Build();
        app.UseAuthentication(); app.UseAuthorization();
        app.MapCustomHealthChecks();
        await app.StartAsync();
        using var client = app.GetTestClient();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health/live")).StatusCode);
        var ready = await client.GetAsync("/health/ready");
        Assert.Equal(dependencyAvailable ? HttpStatusCode.OK : HttpStatusCode.ServiceUnavailable, ready.StatusCode);
        var json = await ready.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Single(json.EnumerateObject());
        Assert.Equal(dependencyAvailable ? "Healthy" : "Unhealthy", json.GetProperty("status").GetString());
        Assert.DoesNotContain("internal-only", await ready.Content.ReadAsStringAsync());
    }
}
