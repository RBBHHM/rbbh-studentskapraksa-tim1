using ClosedXML.Excel;
using System.IO.Compression;
using System.Xml.Linq;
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
using RBBH.ConnectedParties.DL.Entities.Sifarnici;
using RBBH.ConnectedParties.DL.Entities.Report;
using RBBH.ConnectedParties.Helpers.Excel;
using RBBH.ConnectedParties.Localization;
using UnitTests.Mocks.DB;
using UnitTests.Mocks.DB.Limiti;

namespace UnitTests.Helpers;

public sealed class RegistryWorkbookRoundTripTests
{
    [Fact]
    public void DropdownPromptsUseTheActiveLanguagePackWithoutChangingFormatValues()
    {
        using var scope = BackendMessages.Use(new Dictionary<string, string>
        {
            ["workbook.dropdown.title"] = "Select a value",
            ["workbook.dropdown.prompt"] = "Select from the list.",
            ["workbook.dropdown.error-title"] = "Invalid value",
            ["workbook.dropdown.error-message"] = "Use an offered value."
        });
        var bytes = RegistryExcelExporter.Create("Test", ["Rezidentnost"], [],
            includeTitle: true, dropdowns: new Dictionary<string, IReadOnlyList<string>>
            {
                ["Rezidentnost"] = ["Rezident", "Nerezident"]
            });
        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var xml = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var validation = XDocument.Load(xml).Descendants().Single(element => element.Name.LocalName == "dataValidation");
        Assert.Equal("Select a value", (string?)validation.Attribute("promptTitle"));
        Assert.Equal("Select from the list.", (string?)validation.Attribute("prompt"));
        Assert.Equal("Invalid value", (string?)validation.Attribute("errorTitle"));
        Assert.Equal("Use an offered value.", (string?)validation.Attribute("error"));
    }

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

        var controller = new LegalEntityController(sourceService, Mock.Of<IAuditService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var file = Assert.IsType<FileContentResult>(await controller.Export(source));
        using (var zip = new ZipArchive(new MemoryStream(file.FileContents), ZipArchiveMode.Read))
        {
            using var xml = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
            var validation = XDocument.Load(xml).Descendants()
                .Single(element => element.Name.LocalName == "dataValidation" &&
                    (string?)element.Attribute("sqref") == "B3:B5002");
            Assert.False(bool.TryParse((string?)validation.Attribute("showDropDown"), out var hidden) && hidden ||
                (string?)validation.Attribute("showDropDown") == "1");
        }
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
            Assert.True(sheet.Column("L").Width >= 25);
            Assert.True(sheet.Column("J").Width >= "Opis povezanosti".Length + 5);
            AssertDropdown(sheet, "B3", "Rezident", "Nerezident");
            AssertDropdown(sheet, "K3", "Da", "Ne");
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
        var file = Assert.IsType<FileContentResult>(await controller.Export(source));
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
            AssertDropdown(sheet, "C3", "Rezident", "Nerezident");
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
    public void LegalTemplateFormatsTypedTaxNumbersAsTextAndPastedIntegersWithoutAnExponent()
    {
        using var language = RBBH.ConnectedParties.Localization.BackendMessages.Use(RBBH.ConnectedParties.Localization.BackendMessages.All);
        var bytes = LegalEntityService.CreateImportTemplate(new Dictionary<string, IReadOnlyList<string>>());
        using (var workbook = new XLWorkbook(new MemoryStream(bytes)))
        {
            Assert.Equal("@", workbook.Worksheet(1).Cell("C3").Style.NumberFormat.Format);
            Assert.True(workbook.Worksheet(1).Column("C").Width >= 23);
        }

        using var zip = new ZipArchive(new MemoryStream(bytes), ZipArchiveMode.Read);
        using var sheetXml = zip.GetEntry("xl/worksheets/sheet1.xml")!.Open();
        var sheet = XDocument.Load(sheetXml).Root!;
        var ns = sheet.Name.Namespace;
        var rule = sheet.Elements(ns + "conditionalFormatting")
            .Single(format =>
                // ClosedXML may consolidate adjacent identifier ranges in the serialized worksheet.
                ((string?)format.Attribute("sqref") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries)
                    .Any(range => range is "C3:C5002" or "C3:D5002" or "C3:E5002" or "C3:F5002"))
            .Element(ns + "cfRule")!;
        Assert.Equal("expression", (string?)rule.Attribute("type"));
        Assert.Equal("IF(ISNUMBER(C3),C3=TRUNC(C3),FALSE)", rule.Element(ns + "formula")?.Value);

        using var stylesXml = zip.GetEntry("xl/styles.xml")!.Open();
        var differentialStyles = XDocument.Load(stylesXml).Root!.Element(ns + "dxfs")!;
        var formatIndex = (int)rule.Attribute("dxfId")!;
        var formatCode = differentialStyles.Elements(ns + "dxf").ElementAt(formatIndex)
            .Element(ns + "numFmt")?.Attribute("formatCode");
        Assert.Equal("0", (string?)formatCode);
    }

    [Fact]
    public async Task LegalTemplateImportsMatbrojAndKeepsLeadingZeros()
    {
        using var target = InMemoryContextFactory.Create();
        var service = new LegalEntityService(target, NullLogger<LegalEntityService>.Instance);
        var controller = new LegalEntityController(service, Mock.Of<IAuditService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        using var stream = FillTemplate(await controller.DownloadImportTemplate(target), new Dictionary<string, string>
        {
            ["Naziv"] = "Example Company", ["Tip"] = "Nerezident", ["FBA ID"] = "00012",
            ["Matbroj"] = "00200", ["Osnov povezanosti"] = "VL", ["Povezano lice s Bankom"] = "Da",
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
        var controller = new RelatedPersonController(service, Mock.Of<IAuditService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        using var stream = FillTemplate(await controller.DownloadImportTemplate(target), new Dictionary<string, string>
        {
            ["Ime"] = "Example", ["Prezime"] = "Person", ["Rezidentnost"] = "Nerezident",
            ["Broj pasoša"] = "BA123", ["FBA ID"] = "00012", ["Osnov povezanosti"] = "VL",
            ["Osnov posebnog odnosa"] = "UPRAVA", ["Datum od"] = "01.01.2026", ["Datum do"] = "31.12.2026",
            ["Članovi porodice"] = answer, ["Povezano lice s Bankom"] = "Da", ["Lice u posebnom odnosu sa Bankom"] = "Da",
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
        var controller = new LimitController(service, Mock.Of<IAuditService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        using var stream = FillTemplate(await controller.DownloadImportTemplate(target), new Dictionary<string, string>
        {
            ["FBA ID"] = "9001", ["Tip limita"] = LimitFixture.ValidTipLimita,
            ["Odobreni limit"] = "1000", ["Maksimalna očekivana utilizacija"] = "500"
        });

        var result = await service.Import(stream, "importer", default);

        Assert.Empty(result.Errors);
        Assert.Equal(1, result.Imported);
        Assert.Contains(target.Limiti, limit => limit.LegalEntityId == fixture.ValidLegalEntityId2 && limit.CreatedBy == "importer");
    }

    [Fact]
    public async Task TemplatesOfferOnlyActiveCodebookChoicesAndValidateEmptyRows()
    {
        using var db = InMemoryContextFactory.Create();
        var definition = new CodeListDefinition { Name = "OSNOV_POVEZANOSTI" };
        var special = new CodeListDefinition { Name = "OSNOV_POSEBNOG_ODNOSA" };
        var limits = new CodeListDefinition { Name = "VRSTE_LIMITA" };
        db.CodeListDefinitions.AddRange(definition, special, limits);
        db.CodeLists.AddRange(
            new CodeList { Definition = definition, Kod = "VL", Naziv = "Vlasništvo", KreiraoKorisnik = "test" },
            new CodeList { Definition = definition, Kod = "OLD", Naziv = "Neaktivno", Aktivan = false, KreiraoKorisnik = "test" },
            new CodeList { Definition = special, Kod = "NKF", Naziv = "Nosilac ključne funkcije", KreiraoKorisnik = "test" },
            new CodeList { Definition = limits, Kod = "SATAOVL", Naziv = "Odobreni limit", KreiraoKorisnik = "test" });
        await db.SaveChangesAsync();

        var choices = await WorkbookDropdowns.Load(db, default);
        var controller = new LegalEntityController(
            new LegalEntityService(db, NullLogger<LegalEntityService>.Instance), Mock.Of<IAuditService>())
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var file = Assert.IsType<FileContentResult>(await controller.DownloadImportTemplate(db));
        using var workbook = new XLWorkbook(new MemoryStream(file.FileContents));
        var sheet = workbook.Worksheet(1);
        Assert.Equal("Pravna lica", sheet.Cell("A1").GetString());
        Assert.Equal("@", sheet.Cell("C3").Style.NumberFormat.Format);
        Assert.Equal("@", sheet.Cell("C5002").Style.NumberFormat.Format);
        Assert.True(sheet.Column(3).Width >= 23);
        var column = sheet.Row(2).CellsUsed().Single(cell => cell.GetString() == "Osnov povezanosti").Address.ColumnNumber;
        Assert.True(sheet.Column(column).Width >= "Osnov povezanosti".Length + 5);
        AssertDropdown(sheet, $"{XLHelper.GetColumnLetterFromNumber(column)}3", "VL");
        AssertDropdown(sheet, $"{XLHelper.GetColumnLetterFromNumber(column)}5002", "VL");
        Assert.DoesNotContain("Vlasništvo", choices["Osnov povezanosti"]);
        Assert.DoesNotContain("OLD", choices["Osnov povezanosti"]);
        Assert.Equal(["NKF"], choices["Osnov posebnog odnosa"]);
        Assert.Equal(["SATAOVL"], choices["Tip limita"]);
    }

    [Fact]
    public async Task CapitalExportIncludesCurrentAndAllPastPeriodsWithTitleAndAmalia()
    {
        using var db = InMemoryContextFactory.Create();
        db.Capitals.AddRange(
            new Capital { CoreCapital = 10, RegulatoryCapital = 20, SupplementaryCapital = 30,
                CapitalDate = new DateTime(2024, 1, 1), ValidTill = new DateTime(2024, 12, 31), IsActive = false },
            new Capital { CoreCapital = 11, RegulatoryCapital = 21, SupplementaryCapital = 31,
                CapitalDate = new DateTime(2025, 1, 1), ValidTill = new DateTime(2025, 12, 31), IsActive = false },
            new Capital { CoreCapital = 12, RegulatoryCapital = 22, SupplementaryCapital = 32,
                CapitalDate = new DateTime(2026, 1, 1), ValidTill = new DateTime(2026, 12, 31), IsActive = true });
        await db.SaveChangesAsync();

        var file = Assert.IsType<FileContentResult>(
            await new CapitalController(new CapitalService(db)).Export(default));
        using var workbook = new XLWorkbook(new MemoryStream(file.FileContents));
        var sheet = workbook.Worksheet(1);
        AssertTitleAndFont(sheet, "Kapital");
        Assert.Equal(12m, sheet.Cell("A3").GetValue<decimal>());
        Assert.Equal(11m, sheet.Cell("A4").GetValue<decimal>());
        Assert.Equal(10m, sheet.Cell("A5").GetValue<decimal>());
        Assert.True(sheet.Column(4).Width >= 25);
    }

    private static MemoryStream FillTemplate(IActionResult template, IReadOnlyDictionary<string, string> values)
    {
        var file = Assert.IsType<FileContentResult>(template);
        using var downloaded = new MemoryStream(file.FileContents);
        using var workbook = new XLWorkbook(downloaded);
        var sheet = workbook.Worksheet(1);
        Assert.Equal(2, sheet.LastRowUsed()!.RowNumber());
        var columns = sheet.Row(2).CellsUsed().ToDictionary(cell => cell.GetString(), cell => cell.Address.ColumnNumber);
        foreach (var (header, value) in values)
            sheet.Cell(3, columns[header]).Value = value;
        var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        return stream;
    }

    private static void AssertDropdown(IXLWorksheet sheet, string address, params string[] expected)
    {
        var validation = sheet.Cell(address).GetDataValidation();
        Assert.True(validation.AllowedValues == XLAllowedValues.List,
            $"{address}: {validation.AllowedValues}, header: {sheet.Cell(2, sheet.Cell(address).Address.ColumnNumber).GetString()}");
        Assert.Equal(XLErrorStyle.Stop, validation.ErrorStyle);
        Assert.True(validation.ShowInputMessage);
        Assert.Equal(XLColor.FromHtml("#FFD24D"), sheet.Cell(sheet.AutoFilter.Range!.RangeAddress.FirstAddress.RowNumber,
            sheet.Cell(address).Address.ColumnNumber).Style.Fill.BackgroundColor);
        var name = validation.Value.TrimStart('=');
        var range = sheet.Workbook.DefinedName(name)!.Ranges.Single();
        Assert.Equal(expected, range.Cells().Select(cell => cell.GetString()).ToArray());
        Assert.Equal(XLWorksheetVisibility.VeryHidden, range.Worksheet.Visibility);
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
