using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;
using RBI.Localization;
using RBBH.RelatedPartiesRegister.Web.Api;
using RBBH.RelatedPartiesRegister.Web.Components;

namespace Web.Blazor.Tests;

public sealed class LocalizationCompletionTests
{
    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RelatedPartiesRegister", "RelatedPartiesRegister.slnx"))) directory = directory.Parent;
        return Path.Combine(directory!.FullName, "RelatedPartiesRegisterPortal", "Tests", "Fixtures");
    }
    [Fact]
    public void AllThreeBusinessCatalogsHaveIdenticalKeysAndPlaceholders()
    {
        var sets = new List<string[]>();
        foreach (var culture in new[] { "bs", "en", "de" })
        {
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "Localization", culture + ".json")));
            var properties = document.RootElement.GetProperty("translations").EnumerateObject().ToArray();
            Assert.Equal(properties.Length, properties.Select(item => item.Name).Distinct().Count());
            Assert.All(properties, item => Assert.False(string.IsNullOrWhiteSpace(item.Value.GetString()), item.Name));
            sets.Add(properties.Select(item => item.Name).Order().ToArray());
        }
        Assert.Equal(sets[0], sets[1]);
        Assert.Equal(sets[0], sets[2]);
        var english = Read("en");
        foreach (var culture in new[] { "bs", "de" })
        {
            var localized = Read(culture);
            foreach (var (key, text) in english)
            {
                var pattern = @"\{\d+(?::[^}]*)?\}";
                Assert.Equal(System.Text.RegularExpressions.Regex.Matches(text, pattern).Select(m => m.Value).Order(),
                    System.Text.RegularExpressions.Regex.Matches(localized[key], pattern).Select(m => m.Value).Order());
            }
        }
    }
    private static Dictionary<string, string> Read(string culture)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "Localization", culture + ".json")));
        return doc.RootElement.GetProperty("translations").EnumerateObject()
            .ToDictionary(item => item.Name, item => item.Value.GetString()!);
    }

    [Fact]
    public async Task RuntimeResourcesNotifyShellWhenDelayedPackArrives()
    {
        var api = new Mock<ILocalizationApi>();
        var pending = new TaskCompletionSource<RuntimeResourcePack>(TaskCreationOptions.RunContinuationsAsynchronously);
        api.Setup(client => client.LanguagesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RuntimeLanguages([new("BS", "Bosanski")]));
        api.Setup(client => client.ResourcesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(pending.Task);
        var resources = new RuntimeResources(api.Object);
        string? translated = null;
        resources.Changed += () =>
        {
            if (resources.TryGet("nav.home", out var label)) translated = label;
        };

        var first = resources.EnsureAsync();
        var second = resources.EnsureAsync();
        Assert.False(resources.HasResources);
        pending.SetResult(new RuntimeResourcePack("BS", "BS", "1", [new("nav.home", "Pregled", null, null)]));
        await Task.WhenAll(first, second);

        Assert.True(resources.HasResources);
        Assert.Equal("Pregled", translated);
        api.Verify(client => client.ResourcesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RelationshipBasisUsesOnlyDatabaseResourcesForStatutoryAndCustomCodes()
    {
        var api = new Mock<ILocalizationApi>();
        api.Setup(client => client.LanguagesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RuntimeLanguages([new("BS", "Bosanski")]));
        api.Setup(client => client.ResourcesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RuntimeResourcePack("BS", "BS", "1",
                [new("basis.zob2v5.label", "Statutory basis", null, null),
                 new("basis.zob2v5.description", "Database statute description", null, null),
                 new("legal.basis.custom", "Custom basis", "Custom description", null)]));
        var runtime = new RuntimeResources(api.Object);
        await runtime.EnsureAsync();
        Assert.Equal(new ReferenceOption("ZOB-2-V-5", "Statutory basis", "Database statute description"),
            runtime.LocalizeRelationshipBasis(new("ZOB-2-V-5", "Legacy label", "Legacy description")));
        Assert.Equal(new ReferenceOption("CUSTOM", "Custom basis", "Custom description"),
            runtime.LocalizeRelationshipBasis(new("CUSTOM", "Legacy label", "Legacy description")));
        Assert.Equal(new ReferenceOption("UNKNOWN", "legal.basis.unknown", null),
            runtime.LocalizeRelationshipBasis(new("UNKNOWN", "Legacy label", "Legacy description")));
    }

    [Fact]
    public async Task AppTextReturnsDatabaseValuesOrUntranslatedKeys()
    {
        var api = new Mock<ILocalizationApi>();
        api.Setup(client => client.LanguagesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RuntimeLanguages([new("BS", "Bosanski")]));
        api.Setup(client => client.ResourcesAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new RuntimeResourcePack("BS", "BS", "1", [new("guide.title", "Database title", null, null)]));
        var runtime = new RuntimeResources(api.Object);
        var text = new AppText(runtime);
        Assert.Equal("guide.title", text["guide.title"]);
        await runtime.EnsureAsync();
        Assert.Equal("Database title", text["guide.title"]);
        Assert.Equal("missing.safe-key", text["missing.safe-key"]);
        Assert.Equal("missing.format", text.Format("missing.format", 1));
    }

    [Fact]
    public void DatabaseOnlyModeNeverLoadsStaticCatalogsEvenWhenFilesExist()
    {
        var services = new ServiceCollection(); services.AddLogging();
        services.AddSingleton(Mock.Of<IHostEnvironment>(environment => environment.ContentRootPath == Root()));
        services.AddRbiLocalization(options =>
        {
            options.DefaultCulture = "bs";
            options.DisableStaticResources = true;
        });
        using var provider = services.BuildServiceProvider(); using var scope = provider.CreateScope();
        var localizer = scope.ServiceProvider.GetRequiredService<IRbiLocalizer>();
        Assert.Equal("guide.title", localizer["guide.title"]);
        Assert.Equal("state.retry", localizer["state.retry"]);
    }

    [Fact]
    public void SharedPlatformCatalogCanReadTestOnlyFixturesWhenExplicitlyEnabled()
    {
        var services = new ServiceCollection(); services.AddLogging();
        services.AddSingleton(Mock.Of<IHostEnvironment>(environment => environment.ContentRootPath == Root()));
        services.AddRbiLocalization(options => options.DefaultCulture = "bs");
        using var provider = services.BuildServiceProvider(); using var scope = provider.CreateScope();
        var catalog = provider.GetRequiredService<RbiCultureCatalog>();
        Assert.Equal("bs", catalog.DefaultCulture); Assert.Equal(new[] { "bs", "de", "en" }, catalog.SupportedCultures.Order().ToArray());
        var previous = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
            var localizer = scope.ServiceProvider.GetRequiredService<IRbiLocalizer>();
            Assert.Equal("User guide", localizer["guide.title"]);
            Assert.Equal("missing.safe-key", localizer["missing.safe-key"]);
            CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("de");
            Assert.Equal("Benutzerhandbuch", localizer["guide.title"]);
            Assert.Equal("Erneut versuchen", localizer["state.retry"]);
        }
        finally { CultureInfo.CurrentUICulture = previous; }
    }
}
