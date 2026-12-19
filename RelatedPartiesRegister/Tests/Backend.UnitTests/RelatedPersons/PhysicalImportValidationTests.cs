using ClosedXML.Excel;
using Microsoft.Extensions.Options;
using Moq;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.BL.Services;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using RBBH.ConnectedParties.DL.Entities.Sifarnici;
using UnitTests.Mocks.DB;

namespace UnitTests.RelatedPersons;

public sealed class PhysicalImportValidationTests
{
    [Fact]
    public async Task ReportsIndependentErrorsOnTheSameRowWithoutUsingTheDatabase()
    {
        await using var db = InMemoryContextFactory.Create();
        var service = new RelatedPersonService(db, Mock.Of<IEmailService>(), Options.Create(new EmailSettings()));
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Import");
        string[] headers = ["Ime", "Prezime", "Rezidentnost", "JMBG", "Broj pasoša", "FBA ID", "Osnov povezanosti",
            "Osnov posebnog odnosa", "Datum od", "Datum do", "Izjava bez članova porodice", "Pov. lice sa Bankom",
            "Lice u posebnom odnosu sa Bankom", "Poseban ugovor", "Malus & Clawback"];
        for (var column = 0; column < headers.Length; column++) sheet.Cell(1, column + 1).Value = headers[column];
        sheet.Cell(2, 3).Value = "Rezident";
        sheet.Cell(2, 4).Value = "1111111111111";
        sheet.Cell(2, 9).Value = 125;
        sheet.Cell(2, 10).Value = 215;
        await db.DisposeAsync();
        using var stream = new MemoryStream(); workbook.SaveAs(stream); stream.Position = 0;
        var result = await service.ImportFromExcelAsync(stream, "fixture");
        Assert.Equal(0, result.Imported);
        Assert.Equal(1, result.Failed);
        Assert.Contains(result.Details, issue => issue.Row == 2 && issue.Field == "firstName" && issue.Message == "validation.person.first.name.required");
        Assert.Contains(result.Details, issue => issue.Row == 2 && issue.Field == "lastName");
        Assert.Contains(result.Details, issue => issue.Row == 2 && issue.Field == "dateFrom");
        Assert.Contains(result.Details, issue => issue.Row == 2 && issue.Field == "dateTo");
        Assert.Contains(result.Details, issue => issue.Row == 2 && issue.Field == "connectedWithBank");
    }

    [Fact]
    public async Task PhysicalExportReadsSpecialRelationshipDescriptionFromCodebook()
    {
        await using var db = InMemoryContextFactory.Create();
        db.CodeLists.Add(new CodeList
        {
            Kategorija = "OSNOV_POSEBNOG_ODNOSA",
            Kod = "UPRAVA",
            Naziv = "Mitglied des Vorstands",
            Opis = "Approved codebook explanation",
            KreiranDatum = DateTime.UtcNow,
            KreiraoKorisnik = "fixture"
        });
        db.RelatedPersons.Add(new RelatedPerson
        {
            FirstName = "Example",
            LastName = "Person",
            SpecialRelationBasis = "UPRAVA",
            CreatedBy = "fixture"
        });
        await db.SaveChangesAsync();
        var service = new RelatedPersonService(db, Mock.Of<IEmailService>(), Options.Create(new EmailSettings()));
        var result = await service.ExportData(default);
        Assert.True(result.IsSuccessful);
        var exported = Assert.Single(result.Value);
        Assert.Equal("Approved codebook explanation", exported.SpecialRelationBasisDescription);
    }

    [Fact]
    public async Task CorruptWorkbookHasSafeFileValidationAndDoesNotPersist()
    {
        await using var db = InMemoryContextFactory.Create();
        var service = new RelatedPersonService(db, Mock.Of<IEmailService>(), Options.Create(new EmailSettings()));
        using var stream = new MemoryStream("not-an-xlsx-private-marker"u8.ToArray());
        var error = await Assert.ThrowsAsync<ValidationException>(() => service.ImportFromExcelAsync(stream, "fixture"));
        Assert.Equal("file", error.Field);
        Assert.DoesNotContain("private-marker", error.Message);
        Assert.Empty(db.RelatedPersons);
    }
}
