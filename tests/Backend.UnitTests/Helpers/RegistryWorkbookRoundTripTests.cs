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
    public async Task LegalExportGroupsRegistrationAndAuditFieldsAndCanBeImported()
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
            Assert.Equal("Matični broj registracije", sheet.Cell("F1").GetString());
            Assert.Equal("00200", sheet.Cell("F2").GetString());
            Assert.Equal("Velika izloženost", sheet.Cell("I1").GetString());
            Assert.Equal("creator", sheet.Cell("P2").GetString());
            Assert.Equal("Verifikovano", sheet.Cell("U1").GetString());
        }

        stream.Position = 0;
        var targetService = new LegalEntityService(target, NullLogger<LegalEntityService>.Instance);
        var result = await targetService.ImportFromExcelAsync(stream, "importer");
        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Imported);
        var item = Assert.Single(target.LegalEntities);
        Assert.Equal("00012", item.FbaId);
        Assert.Equal("00200", item.MaticniBroj);
        Assert.True(item.IsLargeExposure);
        Assert.Equal("importer", item.CreatedBy);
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
            Assert.Equal("Opis zakona za osnov povezanosti", sheet.Cell("H1").GetString());
            Assert.Equal("Opis osnova posebnog odnosa", sheet.Cell("J1").GetString());
            Assert.Equal("Ime i prezime povezanog lica", sheet.Cell("K1").GetString());
            Assert.Equal("Zulu Example", sheet.Cell("K2").GetString());
            Assert.Equal("Verifikovano", sheet.Cell("AC1").GetString());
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
