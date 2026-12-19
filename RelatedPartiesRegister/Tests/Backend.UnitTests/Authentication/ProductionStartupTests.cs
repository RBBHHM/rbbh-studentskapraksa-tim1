using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Moq;
using RBBH.ConnectedParties.IoC.Extensions.Authentication;
using RBBH.ConnectedParties.IoC.Extensions.Databases;

namespace UnitTests.Authentication;

public sealed class ProductionStartupTests
{
    [Fact]
    public void ProductionHttpAuthorityIsRejectedByHostStartupValidation()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        var environment = Environment("Production");
        services.AddSingleton(environment); services.AddSingleton<IHostEnvironment>(environment);
        services.AddAuthenticationExtension(Config(new Dictionary<string, string?>
        {
            ["KeycloakSettings:Issuer"] = "http://id.example.test/realms/fixture",
            ["KeycloakSettings:ClientId"] = "fixture", ["KeycloakSettings:ClientSecret"] = "synthetic-not-a-credential",
            ["KeycloakSettings:Audience"] = "fixture"
        }), environment);
        using var provider = services.BuildServiceProvider();
        Assert.Contains("HTTPS", Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IStartupValidator>().Validate()).Message);
    }

    private static IConfiguration Config(Dictionary<string, string?>? values = null) =>
        new ConfigurationBuilder().AddInMemoryCollection(values ?? []).Build();
    private static IWebHostEnvironment Environment(string name) => Mock.Of<IWebHostEnvironment>(item => item.EnvironmentName == name);

    [Theory]
    [InlineData("Production")]
    [InlineData("UAT")]
    public void MissingAuthenticationAndDatabaseAreRejectedBeforeServingTraffic(string name)
    {
        var environment = Environment(name);
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddAuthenticationExtension(Config(), environment));
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddDatabaseExtension(Config()));
    }

    [Fact]
    public void LegacyDisabledFlagCannotBypassMissingKeycloakConfiguration()
    {
        var settings = Config(new Dictionary<string, string?> { ["KeycloakSettings:Enabled"] = "false" });
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAuthenticationExtension(settings, Environment("Development")));
        Assert.Contains("KeycloakSettings:Issuer", error.Message);
    }

    [Fact]
    public void MissingKeycloakConfigurationFailsInDevelopment()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddAuthenticationExtension(Config(), Environment("Development")));
        Assert.Contains("KeycloakSettings:Issuer", error.Message);
    }

    [Fact]
    public void MissingDatabaseConfigurationFailsInDevelopment()
    {
        var error = Assert.Throws<InvalidOperationException>(() =>
            new ServiceCollection().AddDatabaseExtension(Config()));
        Assert.Contains("Database__ServerName", error.Message);
    }
}
