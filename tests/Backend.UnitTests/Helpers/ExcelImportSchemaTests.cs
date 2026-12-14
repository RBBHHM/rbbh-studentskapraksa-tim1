using ClosedXML.Excel;
using FluentAssertions;
using RBBH.ConnectedParties.Helpers.Excel;

namespace UnitTests.Helpers;

public sealed class ExcelImportSchemaTests
{
    private static readonly ExcelImportSchema.Column[] Columns =
    [
        new("Naziv / Name", "Naziv", "Name"),
        new("Tip / Type", "Tip", "Type")
    ];

    [Fact]
    public void IdentifierTextReadsStoredIntegerAndPreservesTextLeadingZero()
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.AddWorksheet("Import");
        var numeric = sheet.Cell("A1");
        numeric.Value = 1234567890125d;
        numeric.Style.NumberFormat.Format = "0.00E+00";
        var text = sheet.Cell("A2");
        text.Value = "0123456789012";
        var exponentText = sheet.Cell("A3");
        exponentText.Value = "1.23457E+12";

        ExcelImportSchema.IdentifierText(numeric).Should().Be("1234567890125");
        ExcelImportSchema.IdentifierText(text).Should().Be("0123456789012");
        ExcelImportSchema.IdentifierText(exponentText).Should().Be("1.23457E+12");
    }

    [Fact]
    public void SlashDatesUseDayThenMonth()
    {
        ExcelImportSchema.ParseOptionalDate("12/4/2026", "Datum od").Should().Be(new DateTime(2026, 4, 12));
    }

    [Fact]
    public void Validate_RejectsUnrelatedWorkbook()
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.AddWorksheet("Random");
        worksheet.Cell(1, 1).Value = "Completely unrelated";
        worksheet.Cell(1, 2).Value = "Spreadsheet";
        worksheet.Cell(2, 1).Value = "Some value";

        var errors = ExcelImportSchema.Validate(worksheet, Columns);

        errors.Should().Contain(error => error.Contains("neispravno zaglavlje"));
    }

    [Fact]
    public void Validate_AcceptsApprovedEnglishAliases()
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.AddWorksheet("Import");
        worksheet.Cell(1, 1).Value = "Name";
        worksheet.Cell(1, 2).Value = "Type";
        worksheet.Cell(2, 1).Value = "Example";
        worksheet.Cell(2, 2).Value = "Resident";

        ExcelImportSchema.Validate(worksheet, Columns).Should().BeEmpty();
    }

    [Fact]
    public void Validate_RejectsHeaderWithoutDataRows()
    {
        using var workbook = new XLWorkbook();
        var worksheet = workbook.AddWorksheet("Import");
        worksheet.Cell(1, 1).Value = "Naziv";
        worksheet.Cell(1, 2).Value = "Tip";

        ExcelImportSchema.Validate(worksheet, Columns)
            .Should().Contain(error => error.Contains("nema nijedan red podataka"));
    }
}
