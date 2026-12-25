using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using RBBH.RelatedPartiesRegister.Web.Api;
using RBBH.RelatedPartiesRegister.Web.Components;
using RBBH.RelatedPartiesRegister.Web.Components.Layout;

namespace Web.Blazor.Tests;

public sealed class ReportGenerationStatusTests
{
    [Fact]
    public async Task ProgressAnnouncesSelectedPeriodWithoutInventingPercent()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(new AppText(new RuntimeResources(Mock.Of<ILocalizationApi>())));
        await using var provider = services.BuildServiceProvider();
        await using var renderer = new HtmlRenderer(provider, provider.GetRequiredService<ILoggerFactory>());
        var html = await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var component = await renderer.RenderComponentAsync<ReportGenerationStatus>(
                ParameterView.FromDictionary(new Dictionary<string, object?>
                {
                    [nameof(ReportGenerationStatus.LoadingLabel)] = "Loading",
                    [nameof(ReportGenerationStatus.ReportLabel)] = "Monthly",
                    [nameof(ReportGenerationStatus.PeriodLabel)] = "November 2026"
                }));
            return component.ToHtmlString();
        });
        Assert.Contains("role=\"status\"", html);
        Assert.Contains("November 2026", html);
        Assert.Contains("aria-label=\"Loading\"", html);
        Assert.Contains("<progress", html);
        Assert.DoesNotContain("value=", html);
        Assert.DoesNotContain("aria-valuenow", html);
    }
}
