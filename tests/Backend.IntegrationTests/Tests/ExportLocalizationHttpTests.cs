using System.Net;
using ClosedXML.Excel;
using IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.Entities.Sifarnici;
using RBBH.ConnectedParties.Localization;

namespace IntegrationTests.Tests;

public abstract class ExportLocalizationFixture : AuthenticatedApiFixture
{
    protected override void ConfigureServices(IServiceCollection services)
    { services.AddScoped<ICapitalService, CapitalService>(); services.AddScoped<ICodeListService, CodeListService>(); }
}

public sealed class ExportLocalizationHttpTests : ExportLocalizationFixture
{
    [Fact]
    public async Task CapitalExportHeadersResolveFromResourceKeysNotLiterals()
    {
        await InDatabase(async db =>
        {
            db.Capitals.Add(new() { RegulatoryCapital = 100, CoreCapital = 50, SupplementaryCapital = 10, CreatedBy = "fixture" });
            await db.SaveChangesAsync();
        });

        var response = await Client.GetAsync("/api/capital/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        var sheet = workbook.Worksheet(1);

        Assert.Equal(BackendMessages.Message("workbook.export.capital.core"), sheet.Cell(1, 1).GetString());
        Assert.Equal(BackendMessages.Message("workbook.export.capital.regulatory"), sheet.Cell(1, 2).GetString());
        Assert.Equal(BackendMessages.Message("workbook.export.capital.supplementary"), sheet.Cell(1, 3).GetString());
        Assert.Equal(BackendMessages.Message("common.valid.from"), sheet.Cell(1, 4).GetString());
        Assert.Equal(BackendMessages.Message("common.valid.to"), sheet.Cell(1, 5).GetString());
    }

    [Fact]
    public async Task CodeListExportTitleAndHeaderResolveFromResourceKeysNotLiterals()
    {
        await InDatabase(async db =>
        {
            db.CodeLists.Add(new() { Kategorija = "VRSTE_LIMITA", Kod = "X", Naziv = "Fixture value", KreiraoKorisnik = "fixture" });
            await db.SaveChangesAsync();
        });

        var response = await Client.GetAsync("/api/code-lists/VRSTE_LIMITA/export");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var workbook = new XLWorkbook(await response.Content.ReadAsStreamAsync());
        var sheet = workbook.Worksheet(1);

        Assert.Equal(BackendMessages.Message("workbook.export.codelist.title"), sheet.Name);
        Assert.Equal(BackendMessages.Message("common.value"), sheet.Cell(1, 1).GetString());
        Assert.Equal("Fixture value", sheet.Cell(2, 1).GetString());
    }
}
