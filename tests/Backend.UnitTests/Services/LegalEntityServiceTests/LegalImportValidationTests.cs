using ClosedXML.Excel;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.DL.DTO.LegalEntity;
using RBBH.ConnectedParties.Exceptions;
using UnitTests.Mocks.DB;

namespace UnitTests.Services.LegalEntityServiceTests;

public sealed class LegalImportValidationTests
{
    private static readonly string[] Headers = ["Naziv", "Tip", "Porezni broj", "FBA ID", "Matbroj",
        "Osnov povezanosti", "Opis povezanosti", "Pov. lice sa Bankom", "Datum od", "Datum do"];

    public static TheoryData<string, string, bool> Fields => new()
    {
        { "name", new string('Ž', 100), true },
        { "name", new string('Ž', 101), false },
        { "matbroj", "12345", true },
        { "matbroj", "12A", false },
        { "matbroj", new string('1', 50), true },
        { "matbroj", new string('1', 51), false },
        { "matbroj", "١٢٣", false },
        { "fbaId", "١٢٣", false },
        { "fbaId", "12345678901", false }
    };

    [Theory]
    [MemberData(nameof(Fields))]
    public async Task ImportUsesTheSameFieldBoundsAsCreateAndNeverTruncates(string field, string value, bool accepted)
    {
        using var language = RBBH.ConnectedParties.Localization.BackendMessages.Use(RBBH.ConnectedParties.Localization.BackendMessages.All);
        using var db = InMemoryContextFactory.Create();
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance);
        var dto = Valid();
        switch (field)
        {
            case "name": dto.Name = value; break;
            case "matbroj": dto.Matbroj = value; break;
            case "fbaId": dto.FbaId = value; break;
        }
        using var stream = Workbook(dto);
        var imported = await service.ImportFromExcelAsync(stream, "fixture");
        Assert.Equal(accepted ? 1 : 0, imported.Imported);
        Assert.Equal(accepted ? 0 : 1, imported.Failed);
        if (accepted)
        {
            var stored = Assert.Single(db.LegalEntities);
            Assert.Equal(dto.Name, stored.Name);
            Assert.Equal(dto.Matbroj, stored.Matbroj);
        }
        else
        {
            Assert.Empty(db.LegalEntities);
            Assert.Contains("Red 2:", Assert.Single(imported.Errors));
            await Assert.ThrowsAsync<ValidationException>(() => service.CreateAsync(dto, "fixture"));
            Assert.Empty(db.LegalEntities);
            var original = await service.CreateAsync(Valid(), "fixture");
            var update = new UpdateLegalEntityDTO
            {
                Name = dto.Name, IsResident = dto.IsResident, FbaId = dto.FbaId, Matbroj = dto.Matbroj,
                BasisOfConnection = dto.BasisOfConnection,
                ConnectedWithBank = dto.ConnectedWithBank, DateFrom = dto.DateFrom
            };
            await Assert.ThrowsAsync<ValidationException>(() => service.UpdateAsync(original.Id, update, "fixture"));
            Assert.Equal(Valid().Name, Assert.Single(db.LegalEntities).Name);
        }
    }

    [Fact]
    public async Task IncompleteNamedRowIsCountedAsFailedWhileAnotherValidRowIsPersisted()
    {
        using var language = RBBH.ConnectedParties.Localization.BackendMessages.Use(RBBH.ConnectedParties.Localization.BackendMessages.All);
        using var db = InMemoryContextFactory.Create();
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance);
        var missingName = Valid(); missingName.Name = "";
        var valid = Valid(); valid.FbaId = "999";
        using var stream = Workbook(missingName, valid);
        var result = await service.ImportFromExcelAsync(stream, "fixture");
        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Failed);
        Assert.Contains("Naziv", Assert.Single(result.Errors));
        Assert.Equal("999", Assert.Single(db.LegalEntities).FbaId);
    }

    [Fact]
    public async Task ReportAllInvalidFieldsAndSaveOnlyTheValidRow()
    {
        using var language = RBBH.ConnectedParties.Localization.BackendMessages.Use(RBBH.ConnectedParties.Localization.BackendMessages.All);
        using var db = InMemoryContextFactory.Create();
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance);
        var invalid = Valid();
        invalid.Name = "";
        invalid.FbaId = "invalid";
        invalid.Matbroj = "1A";
        invalid.BasisOfConnection = "";
        using var stream = Workbook(invalid, Valid());

        var result = await service.ImportFromExcelAsync(stream, "fixture");

        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Failed);
        Assert.Equal(new[] { "basisOfConnection", "fbaId", "matbroj", "name" },
            result.Details.Select(issue => issue.Field).Order());
        Assert.All(result.Details, issue => Assert.Equal(2, issue.Row));
        Assert.Contains(result.Details, issue => issue.Field == "matbroj" && issue.Message.Contains("samo cifre"));
        Assert.Single(db.LegalEntities);
    }

    [Theory]
    [InlineData(true, "1234567890123", "123", "fbaId", "validation.registry.fba.resident.forbidden")]
    [InlineData(false, "1234567890125", "", "taxNumber", "validation.registry.tax.nonresident.forbidden")]
    public async Task ImportReportsForbiddenAndInvalidOrMissingIdentifiersTogether(
        bool resident, string taxNumber, string fbaId, string forbiddenField, string forbiddenCode)
    {
        using var db = InMemoryContextFactory.Create();
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance);
        var dto = Valid();
        dto.IsResident = resident;
        dto.TaxNumber = taxNumber;
        dto.FbaId = fbaId;
        dto.Matbroj = "1A";
        using var stream = Workbook(dto);

        var result = await service.ImportFromExcelAsync(stream, "fixture");

        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Failed);
        Assert.Equal(new[] { "fbaId", "matbroj", "taxNumber" }, result.Details.Select(issue => issue.Field).Order());
        Assert.Contains(result.Details, issue => issue.Field == forbiddenField && issue.Code == forbiddenCode);
        Assert.All(result.Details, issue => Assert.Equal(2, issue.Row));
    }

    [Fact]
    public async Task ImportAcceptsBlankOptionalRegistration()
    {
        using var db = InMemoryContextFactory.Create();
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance);
        var dto = Valid();
        dto.Matbroj = " ";
        using var stream = Workbook(dto);

        var result = await service.ImportFromExcelAsync(stream, "fixture");

        Assert.Equal(1, result.Imported);
        Assert.Empty(result.Details);
        Assert.Null(Assert.Single(db.LegalEntities).Matbroj);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ResidentWithoutMatbrojMustMatchBankCustomerByTaxNumber(bool found)
    {
        const string taxNumber = "1234567890125";
        const string name = "Kompanija Ž";
        using var db = InMemoryContextFactory.Create();
        var bank = new Mock<IBankReferenceSource>(MockBehavior.Strict);
        bank.SetupGet(source => source.IsConfigured).Returns(true);
        bank.Setup(source => source.Group("000409", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BankGroup("000409", "Fixture GCC"));
        bank.Setup(source => source.Customer(taxNumber, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(found ? new BankCustomer(taxNumber, "0003854", name) : null);
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance, bank: bank.Object);

        var template = LegalEntityService.CreateImportTemplate(new Dictionary<string, IReadOnlyList<string>>());
        using var workbook = new XLWorkbook(new MemoryStream(template));
        var sheet = workbook.Worksheet(1);
        string[] values = [name, "Rezident", taxNumber, "", "", "000409", "Ne", "VL", "Da", "01.01.2026", ""];
        for (var column = 0; column < values.Length; column++)
            sheet.Cell(3, column + 1).Value = values[column];
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;

        var result = await service.ImportFromExcelAsync(stream, "fixture");

        bank.Verify(source => source.Customer(taxNumber, false, It.IsAny<CancellationToken>()), Times.Once);
        if (found)
        {
            Assert.Equal(1, result.Imported);
            Assert.Equal(0, result.Failed);
            Assert.Empty(result.Details);
            Assert.Equal("0003854", Assert.Single(db.LegalEntities).MaticniBroj);
        }
        else
        {
            Assert.Equal(0, result.Imported);
            Assert.Equal(1, result.Failed);
            var issue = Assert.Single(result.Details);
            Assert.Equal(3, issue.Row);
            Assert.Equal("taxNumber", issue.Field);
            Assert.Equal("registry.bank_tax_not_found", issue.Code);
            Assert.Empty(db.LegalEntities);
        }
    }

    [Fact]
    public async Task ResidentCannotBeImportedWhileBankLookupIsUnavailable()
    {
        using var db = InMemoryContextFactory.Create();
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance);
        var dto = Valid();
        dto.IsResident = true;
        dto.TaxNumber = "1234567890125";
        dto.FbaId = null;
        dto.Matbroj = null;
        using var stream = Workbook(dto);

        var error = await Assert.ThrowsAsync<BusinessRuleException>(() => service.ImportFromExcelAsync(stream, "fixture"));

        Assert.Equal("bank_reference.unavailable", error.Code);
        Assert.Equal(503, error.Status);
        Assert.Empty(db.LegalEntities);
    }

    [Theory]
    [InlineData("not-an-excel-file private-marker")]
    [InlineData("PK\u0003\u0004truncated private-marker")]
    public async Task InvalidWorkbookReturnsBusinessValidationWithoutInternalParserDetails(string content)
    {
        using var db = InMemoryContextFactory.Create();
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance);
        using var stream = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(content));
        var error = await Assert.ThrowsAsync<ValidationException>(() => service.ImportFromExcelAsync(stream, "fixture"));
        Assert.Equal("file", error.Field);
        Assert.DoesNotContain("private-marker", error.Message);
        Assert.Empty(db.LegalEntities);
    }

    [Fact]
    public async Task InvalidTemplateReportsAllFieldsWithoutAnyDatabaseOrBankLookup()
    {
        using var db = InMemoryContextFactory.Create();
        var bank = new Mock<IBankReferenceSource>(MockBehavior.Strict);
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance, bank: bank.Object);
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Pravna lica");
        string[] headers = ["Naziv", "Tip", "Porezni broj", "FBA ID", "Matbroj", "GCC broj",
            "Velika izloženost", "Osnov povezanosti", "Pov. lice sa Bankom", "Datum od", "Datum do"];
        for (var column = 0; column < headers.Length; column++)
            sheet.Cell(1, column + 1).Value = headers[column];

        string[] values = ["Test", "Nerezident", "123", "4124", "214", "214", "Ne", "VL", "", "125", "215"];
        for (var column = 0; column < values.Length; column++)
            sheet.Cell(2, column + 1).Value = values[column];

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        stream.Position = 0;
        db.Dispose();

        var result = await service.ImportFromExcelAsync(stream, "fixture");

        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Failed);
        foreach (var field in new[] { "dateFrom", "dateTo", "connectedWithBank", "taxNumber" })
            Assert.Contains(result.Details, issue => issue.Row == 2 && issue.Field == field);
        bank.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task ImportReusesSuccessfulGccWithinWorkbookButNotAcrossImports()
    {
        using var db = InMemoryContextFactory.Create();
        var bank = new Mock<IBankReferenceSource>(MockBehavior.Strict);
        bank.SetupGet(source => source.IsConfigured).Returns(true);
        bank.Setup(source => source.Group("000409", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BankGroup("000409", "Fixture GCC"));
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance, bank: bank.Object);

        async Task Import(string firstFba, string secondFba)
        {
            using var workbook = new XLWorkbook(new MemoryStream(LegalEntityService.CreateImportTemplate(
                new Dictionary<string, IReadOnlyList<string>>())));
            var sheet = workbook.Worksheet(1);
            for (var row = 0; row < 2; row++)
            {
                string[] values = [$"Fixture {row}", "Nerezident", "", row == 0 ? firstFba : secondFba,
                    "", "000409", "Ne", "VL", "Da", "01.01.2026", ""];
                for (var column = 0; column < values.Length; column++)
                    sheet.Cell(row + 3, column + 1).Value = values[column];
            }
            using var stream = new MemoryStream();
            workbook.SaveAs(stream); stream.Position = 0;
            var result = await service.ImportFromExcelAsync(stream, "fixture");
            Assert.Equal(2, result.Imported);
            Assert.Equal(0, result.Failed);
        }

        await Import("101", "102");
        bank.Verify(source => source.Group("000409", It.IsAny<CancellationToken>()), Times.Once);
        await Import("103", "104");
        bank.Verify(source => source.Group("000409", It.IsAny<CancellationToken>()), Times.Exactly(2));
        Assert.Equal(4, db.LegalEntities.Count());
        Assert.All(db.LegalEntities, entity => Assert.Equal("000409", entity.GccNumber));
    }

    [Fact]
    public async Task ImportReusesBankCustomerDataButValidatesNameForEachRow()
    {
        using var db = InMemoryContextFactory.Create();
        var bank = new Mock<IBankReferenceSource>(MockBehavior.Strict);
        bank.SetupGet(source => source.IsConfigured).Returns(true);
        bank.Setup(source => source.Group("000409", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BankGroup("000409", "Fixture GCC"));
        bank.Setup(source => source.Customer("0003854", true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new BankCustomer("1234567890125", "0003854", "Fixture customer"));
        var service = new LegalEntityService(db, NullLogger<LegalEntityService>.Instance, bank: bank.Object);
        using var workbook = new XLWorkbook(new MemoryStream(LegalEntityService.CreateImportTemplate(
            new Dictionary<string, IReadOnlyList<string>>())));
        var sheet = workbook.Worksheet(1);
        for (var row = 0; row < 2; row++)
        {
            string[] values = [row == 0 ? "Fixture customer" : "Different name", "Nerezident", "",
                row == 0 ? "101" : "102", "0003854", "000409", "Ne", "VL", "Da", "01.01.2026", ""];
            for (var column = 0; column < values.Length; column++)
                sheet.Cell(row + 3, column + 1).Value = values[column];
        }
        using var stream = new MemoryStream();
        workbook.SaveAs(stream); stream.Position = 0;
        var result = await service.ImportFromExcelAsync(stream, "fixture");

        Assert.Equal(1, result.Imported);
        Assert.Equal(1, result.Failed);
        Assert.Contains(result.Details, issue => issue.Row == 4 && issue.Code == "registry.bank_name_mismatch");
        Assert.Equal("Fixture customer", Assert.Single(db.LegalEntities).Name);
        bank.Verify(source => source.Customer("0003854", true, It.IsAny<CancellationToken>()), Times.Once);
    }

    private static CreateLegalEntityDTO Valid() => new()
    {
        Name = "Kompanija Ž", IsResident = false, FbaId = "123", Matbroj = "456",
        BasisOfConnection = "VL", ConnectedWithBank = true,
        DateFrom = new DateTime(2026, 1, 1)
    };

    private static MemoryStream Workbook(params CreateLegalEntityDTO[] rows)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Import");
        for (var column = 0; column < Headers.Length; column++) sheet.Cell(1, column + 1).Value = Headers[column];
        for (var row = 0; row < rows.Length; row++)
        {
            var dto = rows[row];
            string[] values = [dto.Name, dto.IsResident ? "Rezident" : "Nerezident", dto.TaxNumber ?? "",
                dto.FbaId ?? "", dto.Matbroj ?? "", dto.BasisOfConnection,
                new string('a', 501), "DA", "01.01.2026", ""];
            for (var column = 0; column < values.Length; column++) sheet.Cell(row + 2, column + 1).Value = values[column];
        }
        var stream = new MemoryStream(); workbook.SaveAs(stream); stream.Position = 0; return stream;
    }
}
