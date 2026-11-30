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
