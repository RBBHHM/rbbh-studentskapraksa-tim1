using ClosedXML.Excel;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using RBBH.ConnectedParties.API.Controllers;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.DTO.LegalEntity;
using RBBH.ConnectedParties.DL.DTO.RelatedPersons;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using RBBH.ConnectedParties.DL.Mapper;
using UnitTests.Mocks.DB;
using UnitTests.Mocks.DB.Limiti;

namespace UnitTests.Helpers;

public sealed class RegistryWorkbookRoundTripTests
{
    [Fact]
    public async Task LegalExportOmitsExtraRegistrationColumnAndCanBeImported()
    {
        using var source = InMemoryContextFactory.Create();
        using var target = InMemoryContextFactory.Create();
        var sourceService = new LegalEntityService(source, NullLogger<LegalEntityService>.Instance);
        await sourceService.CreateAsync(new CreateLegalEntityDTO
        {
            Name = "Company",
            FbaId = "00012",
            Matbroj = "100",
            MaticniBroj = "00200",
            BasisOfConnection = "VL",
            ConnectedWithBank = true,
            IsLargeExposure = true,
            DateFrom = new DateTime(2026, 1, 1)
        }, "creator");

        var controller = new LegalEntityController(sourceService, Mock.Of<IAuditService>());
        var file = Assert.IsType<FileContentResult>(await controller.Export());
        using var stream = new MemoryStream(file.FileContents);
        using (var workbook = new XLWorkbook(stream))
        {
            var sheet = workbook.Worksheet(1);
            AssertTitleAndFont(sheet, "Pravna lica");
            Assert.DoesNotContain(sheet.Row(2).CellsUsed(), cell => cell.GetString() == "Matični broj registracije");
            Assert.Equal("Matbroj", sheet.Cell("E2").GetString());
            Assert.Equal("100", sheet.Cell("E3").GetString());
            Assert.Equal("Velika izloženost", sheet.Cell("H2").GetString());
            Assert.Equal("creator", sheet.Cell("O3").GetString());
            Assert.Equal("Verifikovano", sheet.Cell("T2").GetString());
        }

        stream.Position = 0;
        var targetService = new LegalEntityService(target, NullLogger<LegalEntityService>.Instance);
        var result = await targetService.ImportFromExcelAsync(stream, "importer");
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Imported);
        var item = Assert.Single(target.LegalEntities);
        Assert.Equal("00012", item.FbaId);
        Assert.Null(item.MaticniBroj);
        Assert.Equal("100", item.Matbroj);
        Assert.True(item.IsLargeExposure);
        Assert.Equal("importer", item.CreatedBy);
    }

    [Fact]
    public async Task LegalImportAcceptsThePreviousGroupedExportWithRegistrationColumn()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Pravna lica");
        string[] headers =
        [
            "Naziv", "Rezidentnost", "Porezni broj", "FBA ID", "Matbroj", "Matični broj registracije",
            "GCC broj", "GCC naziv", "Velika izloženost", "Osnov povezanosti", "Opis povezanosti",
            "Povezano lice s Bankom", "Datum od", "Datum do", "Status", "Kreirao", "Kreirano",
            "Izmijenio", "Izmijenjeno", "Verifikovao", "Verifikovano"
        ];
        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(1, column + 1).Value = headers[column];
        sheet.Cell("A2").Value = "Company";
        sheet.Cell("B2").Value = "Nerezident";
        sheet.Cell("D2").Value = "00012";
        sheet.Cell("E2").Value = "100";
        sheet.Cell("F2").Value = "00200";
        sheet.Cell("J2").Value = "VL";
        sheet.Cell("L2").Value = "Da";
        sheet.Cell("M2").Value = new DateTime(2026, 1, 1);
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;

        using var target = InMemoryContextFactory.Create();
        var service = new LegalEntityService(target, NullLogger<LegalEntityService>.Instance);
        var result = await service.ImportFromExcelAsync(stream, "importer");

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Imported);
        Assert.Equal("00200", Assert.Single(target.LegalEntities).MaticniBroj);
    }

    [Fact]
    public async Task PhysicalExportGroupsLinkAndDescriptionFieldsAndImportsChildBeforeParentFromWorkbook()
    {
        MapsterConfiguration.RegisterMappings();
        using var source = InMemoryContextFactory.Create();
        using var target = InMemoryContextFactory.Create();
        var sourceService = new RelatedPersonService(source, Mock.Of<IEmailService>(), Options.Create(new EmailSettings()));
        var parent = await sourceService.Create(Person("Zulu", "BA123", "111", "UPRAVA"), "creator");
        Assert.True(parent.IsSuccessful);
        var child = Person("Alpha", "BA456", "222", "UZA_PORODICA");
        child.RelatedToPersonId = parent.Value.Id;
        Assert.True((await sourceService.Create(child, "creator")).IsSuccessful);

        var controller = new RelatedPersonController(sourceService, Mock.Of<IAuditService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var file = Assert.IsType<FileContentResult>(await controller.Export());
        using var stream = new MemoryStream(file.FileContents);
        using (var workbook = new XLWorkbook(stream))
        {
            var sheet = workbook.Worksheet(1);
            AssertTitleAndFont(sheet, "Fizička lica");
            Assert.Equal("Opis zakona za osnov povezanosti", sheet.Cell("H2").GetString());
            Assert.Equal("Opis osnova posebnog odnosa", sheet.Cell("J2").GetString());
            Assert.Equal("Ime i prezime povezanog lica", sheet.Cell("K2").GetString());
            Assert.Equal("Zulu Example", sheet.Cell("K3").GetString());
            Assert.Equal("Verifikovano", sheet.Cell("AC2").GetString());
        }

        stream.Position = 0;
        var targetService = new RelatedPersonService(target, Mock.Of<IEmailService>(), Options.Create(new EmailSettings()));
        var result = await targetService.ImportFromExcelAsync(stream, "importer");
        Assert.Empty(result.Errors);
        Assert.Equal(2, result.Imported);
        var importedChild = target.RelatedPersons.Single(row => row.FirstName == "Alpha");
        var importedParent = target.RelatedPersons.Single(row => row.FirstName == "Zulu");
        Assert.Equal(importedParent.Id, importedChild.RelatedToPersonId);
    }

    [Fact]
    public async Task LegalTemplateImportsMatbrojAndKeepsLeadingZeros()
    {
        using var target = InMemoryContextFactory.Create();
        var service = new LegalEntityService(target, NullLogger<LegalEntityService>.Instance);
        var controller = new LegalEntityController(service, Mock.Of<IAuditService>());
        using var stream = FillTemplate(controller.DownloadImportTemplate(), new Dictionary<string, string>
        {
            ["Naziv"] = "Example Company", ["Tip"] = "Nerezident", ["FBA ID"] = "00012",
            ["Matbroj"] = "00200", ["Osnov povezanosti"] = "VL", ["Pov. lice sa Bankom"] = "Da",
            ["Datum od"] = "01.01.2026"
        });

        var result = await service.ImportFromExcelAsync(stream, "importer");

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Imported);
        var item = Assert.Single(target.LegalEntities);
        Assert.Equal("00200", item.MaticniBroj);
        Assert.Equal("00012", item.FbaId);
    }

    [Theory]
    [InlineData("Da", false)]
    [InlineData("Ne", true)]
    public async Task PhysicalTemplateTranslatesFamilyAnswerToStoredDeclaration(string answer, bool expectedDeclaration)
    {
        using var target = InMemoryContextFactory.Create();
        var service = new RelatedPersonService(target, Mock.Of<IEmailService>(), Options.Create(new EmailSettings()));
        var controller = new RelatedPersonController(service, Mock.Of<IAuditService>());
        using var stream = FillTemplate(controller.DownloadImportTemplate(), new Dictionary<string, string>
        {
            ["Ime"] = "Example", ["Prezime"] = "Person", ["Rezidentnost"] = "Nerezident",
            ["Broj pasoša"] = "BA123", ["FBA ID"] = "00012", ["Osnov povezanosti"] = "VL",
            ["Osnov posebnog odnosa"] = "UPRAVA", ["Datum od"] = "01.01.2026", ["Datum do"] = "31.12.2026",
            ["Članovi porodice"] = answer, ["Pov. lice sa Bankom"] = "Da", ["Lice u posebnom odnosu sa Bankom"] = "Da",
            ["Poseban ugovor"] = "Ne", ["Malus & Clawback"] = "Ne", ["Identifikovani zaposlenik"] = "Da"
        });

        var result = await service.ImportFromExcelAsync(stream, "importer");

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Imported);
        Assert.Equal(expectedDeclaration, Assert.Single(target.RelatedPersons).DeclarationNoFamilyMembers);
    }

    [Fact]
    public async Task LimitsTemplateImportsWithoutExportOnlyColumns()
    {
        var fixture = new LimitFixture();
        using var target = fixture._dbContext;
        var service = new LimitService(target);
        var controller = new LimitController(service, Mock.Of<IAuditService>());
        using var stream = FillTemplate(controller.DownloadImportTemplate(), new Dictionary<string, string>
        {
            ["FBA ID"] = "9001", ["Tip limita"] = LimitFixture.ValidTipLimita,
            ["Odobreni limit"] = "1000", ["Maksimalna očekivana utilizacija"] = "500"
        });

        var result = await service.Import(stream, "importer", default);

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Imported);
        Assert.Contains(target.Limiti, limit => limit.LegalEntityId == fixture.ValidLegalEntityId2 && limit.CreatedBy == "importer");
    }

    private static MemoryStream FillTemplate(IActionResult template, IReadOnlyDictionary<string, string> values)
    {
        var file = Assert.IsType<FileContentResult>(template);
        using var downloaded = new MemoryStream(file.FileContents);
        using var workbook = new XLWorkbook(downloaded);
        var sheet = workbook.Worksheet(1);
        Assert.Equal(1, sheet.LastRowUsed()!.RowNumber());
        var columns = sheet.Row(1).CellsUsed().ToDictionary(cell => cell.GetString(), cell => cell.Address.ColumnNumber);
        foreach (var (header, value) in values)
            sheet.Cell(2, columns[header]).Value = value;
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static void AssertTitleAndFont(IXLWorksheet sheet, string title)
    {
        Assert.Equal(title, sheet.Cell("A1").GetString());
        Assert.True(sheet.Cell("A1").IsMerged());
        Assert.All(sheet.CellsUsed(), cell => Assert.Equal("Amalia", cell.Style.Font.FontName));
        Assert.Equal(2, sheet.AutoFilter.Range!.RangeAddress.FirstAddress.RowNumber);
    }

    private static CreateRelatedPersonDTO Person(string firstName, string passport, string fba, string specialBasis) => new()
    {
        FirstName = firstName,
        LastName = "Example",
        Residency = ResidencyType.NonResident,
        PassportNumber = passport,
        FBAId = fba,
        RelationBasis = "VL",
        SpecialRelationBasis = specialBasis,
        IsIdentifiedStaff = true,
        DateFrom = new DateTime(2026, 1, 1),
        DateTo = new DateTime(2026, 12, 31)
    };
}
