using System.Text.Json;
using RBBH.RelatedPartiesRegister.Web.Api;
using RBBH.RelatedPartiesRegister.Web.Components.Registry;

namespace Web.Blazor.Tests;

public sealed class GuideContentTests
{
    [Theory]
    [InlineData("FL_VIEW", "physical")]
    [InlineData("PL_VIEW", "legal")]
    [InlineData("LIMITI_VIEW", "limits")]
    [InlineData("KAPITAL_VIEW", "limits")]
    public void SectionsFollowActualPermissionsRatherThanRoleNames(string permission, string section)
    {
        var visible = GuideContent.Visible(new("u", "Name", "user", "u@example.test", ["gost"], [permission]));
        Assert.Contains(visible, item => item.Id == section); Assert.Contains(visible, item => item.Id == "reports"); Assert.DoesNotContain(visible, item => item.Id == "administration");
    }
    [Fact]
    public void ReportingReadRemainsAvailableWithoutMutationPermissionsAndAdminNeedsRealApplicationAccess()
    {
        Assert.Empty(GuideContent.Visible(new("u", null, null, null, [], [])));
        Assert.Equal(["reports", "general"], GuideContent.Visible(new("u", null, null, null, ["gost"], [])).Select(item => item.Id));
        Assert.DoesNotContain(GuideContent.Visible(new("u", null, null, null, ["admin"], [])), item => item.Id == "administration");
        Assert.Contains(GuideContent.Visible(new("u", null, null, null, ["custom-admin"], ["ADMINISTRATION_VIEW"])), item => item.Id == "administration");
    }
    [Theory]
    [InlineData("bs")]
    [InlineData("en")]
    [InlineData("de")]
    public void EveryGuideSectionAndPointHasOwnedResourcesInAllSupportedLanguages(string culture)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RelatedPartiesRegister", "RelatedPartiesRegister.slnx"))) directory = directory.Parent;
        Assert.NotNull(directory);
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "RelatedPartiesRegisterPortal", "Tests", "Fixtures", "Localization", culture + ".json")));
        var resource = document.RootElement.GetProperty("translations");
        var all = GuideContent.Visible(new("u", null, null, null, ["admin"], ["FL_VIEW", "PL_VIEW", "LIMITI_VIEW", "KAPITAL_VIEW", "ADMINISTRATION_VIEW"]));
        Assert.Equal(6, all.Count);
        foreach (var section in all)
        {
            Assert.False(string.IsNullOrWhiteSpace(resource.GetProperty($"guide.{section.Id}.title").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(resource.GetProperty($"guide.{section.Id}.summary").GetString()));
            for (var point = 1; point <= section.Points; point++) Assert.False(string.IsNullOrWhiteSpace(resource.GetProperty($"guide.{section.Id}.point{point}").GetString()));
        }
    }

    [Theory]
    [InlineData("bs", "Izvještajni mjesec", "Zatraži rolu")]
    [InlineData("en", "Reporting month", "Request role")]
    [InlineData("de", "Berichtsmonat", "Rolle beantragen")]
    public void GuideDescribesActualPeriodPickerAndAccessRequest(string culture, string periodLabel, string requestLabel)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "RelatedPartiesRegister", "RelatedPartiesRegister.slnx"))) directory = directory.Parent;
        Assert.NotNull(directory);
        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(directory.FullName, "RelatedPartiesRegisterPortal", "Tests", "Fixtures", "Localization", culture + ".json")));
        var resource = document.RootElement.GetProperty("translations");
        Assert.Contains(periodLabel, resource.GetProperty("guide.reports.point6").GetString());
        Assert.Contains(requestLabel, resource.GetProperty("guide.general.point5").GetString());
    }
}
