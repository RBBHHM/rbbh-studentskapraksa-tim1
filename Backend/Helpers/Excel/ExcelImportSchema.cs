using System.Globalization;
using System.Text;
using ClosedXML.Excel;

namespace RBBH.ConnectedParties.Helpers.Excel;

/// <summary>
/// Validates an import workbook before any row is persisted. Header aliases
/// support the approved Bosnian and English templates while an unrelated
/// spreadsheet is rejected with actionable feedback.
/// </summary>
public static class ExcelImportSchema
{
    public const int MaximumDataRows = 5_000;

    public static XLWorkbook OpenWorkbook(Stream stream)
    {
        try
        {
            WorkbookEnvelope.Validate(stream);
            return new XLWorkbook(stream);
        }
        catch (Exception exception) when (exception is not OperationCanceledException and not OutOfMemoryException)
        {
            throw new RBBH.ConnectedParties.Exceptions.ValidationException("file",
                BackendMessages.Message("workbook.invalid"));
        }
    }

    public static string CellText(IXLCell cell) => cell.DataType == XLDataType.DateTime
        ? cell.GetDateTime().ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)
        : cell.GetString().Trim();

    internal static string IdentifierText(IXLCell cell)
    {
        // Excel may display a pasted number in scientific notation. Read the stored
        // integer directly while retaining any leading zeros from text cells.
        if (cell.DataType == XLDataType.Number)
        {
            var number = cell.GetDouble();
            if (number >= 0 && number <= 999_999_999_999_999d && number == Math.Truncate(number))
                return number.ToString("0", CultureInfo.InvariantCulture);
        }
        return CellText(cell);
    }

    internal static DateTime? ParseOptionalDate(string value, string field)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        if (DateTime.TryParseExact(value, "d/M/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out var slashDate))
            return slashDate;

        if (!value.All(char.IsDigit) &&
            (DateTime.TryParse(value, CultureInfo.GetCultureInfo("bs-BA"), DateTimeStyles.None, out var date) ||
             DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)))
            return date;

        throw new RBBH.ConnectedParties.Exceptions.ValidationException(BackendMessages.Message("workbook.column.date.invalid", field));
    }

    public sealed record Column(string DisplayName, params string[] AcceptedHeaders);

    internal static int FindRegistryHeaderRow(IXLWorksheet worksheet, string title)
    {
        var firstCell = worksheet.Cell(1, 1);
        return !firstCell.HasFormula && CellText(firstCell).Equals(title, StringComparison.OrdinalIgnoreCase) &&
            worksheet.Row(1).CellsUsed().Count() == 1 ? RegistryExcelExporter.TitledHeaderRow : 1;
    }

    public static IReadOnlyList<string> Validate(IXLWorksheet worksheet, IReadOnlyList<Column> columns, int headerRow = 1)
    {
        var errors = new List<string>();
        var lastUsedColumn = worksheet.LastColumnUsed()?.ColumnNumber() ?? 0;
        var lastUsedRow = worksheet.LastRowUsed()?.RowNumber() ?? 0;

        if (lastUsedRow == 0)
            return [BackendMessages.Message("workbook.empty")];

        if (lastUsedColumn != columns.Count)
        {
            errors.Add(
                BackendMessages.Message("workbook.schema.count", columns.Count, lastUsedColumn));
        }

        for (var index = 0; index < columns.Count; index++)
        {
            var header = worksheet.Cell(headerRow, index + 1);
            if (header.HasFormula) { errors.Add(BackendMessages.Message("workbook.header.formula")); continue; }
            var actual = header.GetString().Trim();
            var expected = columns[index];
            if (expected.AcceptedHeaders.Any(alias => Normalize(alias) == Normalize(actual)))
                continue;

            errors.Add(
                BackendMessages.Message("workbook.schema.header", XLHelper.GetColumnLetterFromNumber(index + 1), expected.DisplayName, actual.Length == 0 ? BackendMessages.Message("workbook.value.empty") : actual));
        }

        var dataRows = Math.Max(lastUsedRow - headerRow, 0);
        if (dataRows == 0)
            errors.Add(BackendMessages.Message("workbook.data.empty"));
        else if (dataRows > MaximumDataRows)
            errors.Add(BackendMessages.Message("workbook.data.limit", dataRows, MaximumDataRows));

        if (lastUsedRow <= MaximumDataRows + headerRow && lastUsedColumn <= columns.Count &&
            worksheet.CellsUsed().Any(cell => cell.HasFormula))
            errors.Add(BackendMessages.Message("workbook.data.formula"));
        return errors;
    }

    private static string Normalize(string value)
    {
        var decomposed = value.Trim().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) == UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsLetterOrDigit(character))
                builder.Append(char.ToLowerInvariant(character));
        }
        return builder.ToString();
    }
}
