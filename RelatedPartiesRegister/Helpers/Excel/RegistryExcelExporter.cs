using ClosedXML.Excel;

namespace RBBH.ConnectedParties.Helpers.Excel;

/// <summary>Creates consistently styled RBI workbooks for registry exports.</summary>
public static class RegistryExcelExporter
{
    internal const string LegalTitle = "Pravna lica";
    internal const string PhysicalTitle = "Fizička lica";
    internal const int TitledHeaderRow = 2;

    internal const string WorkbookContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    internal static byte[] CreateTemplate(string sheetName, IReadOnlyList<string> headers,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? dropdowns = null, params int[] textColumns) =>
        Create(sheetName, headers, [], includeTitle: true, textColumns: textColumns, dropdowns: dropdowns);

    public static byte[] Create(
        string sheetName,
        IReadOnlyList<string> headers,
        IEnumerable<IReadOnlyList<object?>> rows,
        bool includeTitle = false,
        IReadOnlyList<int>? textColumns = null,
        IReadOnlyDictionary<string, IReadOnlyList<string>>? dropdowns = null)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(SafeSheetName(sheetName));

        var headerRow = includeTitle ? TitledHeaderRow : 1;
        sheet.Style.Font.FontName = "Amalia";
        sheet.Style.Font.FontSize = 10;

        if (includeTitle)
        {
            var title = sheet.Range(1, 1, 1, headers.Count).Merge();
            title.FirstCell().Value = sheetName;
            title.Style.Fill.BackgroundColor = XLColor.FromHtml("#1B1B1B");
            title.Style.Font.FontColor = XLColor.White;
            title.Style.Font.FontSize = 20;
            title.Style.Font.Bold = true;
            title.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
            title.Style.Alignment.Indent = 1;
            sheet.Row(1).Height = 38;
        }

        for (var column = 0; column < headers.Count; column++)
            sheet.Cell(headerRow, column + 1).Value = headers[column];

        var rowNumber = headerRow + 1;
        var dateColumns = new bool[headers.Count];
        foreach (var row in rows)
        {
            for (var column = 0; column < headers.Count; column++)
            {
                var value = column < row.Count ? row[column] : null;
                var cell = sheet.Cell(rowNumber, column + 1);
                SetValue(cell, value);
                dateColumns[column] |= cell.DataType == XLDataType.DateTime;
            }
            rowNumber++;
        }

        var header = sheet.Range(headerRow, 1, headerRow, headers.Count);
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#FFE600");
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.FromHtml("#1B1B1B");
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Row(headerRow).Height = 26;
        sheet.SheetView.FreezeRows(headerRow);
        sheet.Range(headerRow, 1, rowNumber - 1, headers.Count).SetAutoFilter();
        sheet.Columns(1, headers.Count).AdjustToContents(12, 48);
        for (var index = 0; index < headers.Count; index++)
        {
            var column = sheet.Column(index + 1);
            var minimum = dateColumns[index] ? 25 : 18;
            column.Width = Math.Clamp(Math.Max(column.Width, headers[index].Length + 5), minimum, 54);
        }

        foreach (var index in textColumns ?? [])
        {
            var column = sheet.Column(index);
            column.Style.NumberFormat.Format = "@";
            column.Width = Math.Max(column.Width, 23);
            if (rowNumber == headerRow + 1)
            {
                var firstDataRow = headerRow + 1;
                var input = sheet.Range(firstDataRow, index, headerRow + ExcelImportSchema.MaximumDataRows, index);
                input.Style.NumberFormat.Format = "@";

                // A pasted number can bring a General cell format. Render whole identifiers without an exponent.
                var address = sheet.Cell(firstDataRow, index).Address.ToStringRelative();
                input.AddConditionalFormat()
                    .WhenIsTrue($"IF(ISNUMBER({address}),{address}=TRUNC({address}),FALSE)")
                    .NumberFormat.Format = "0";
            }
        }

        if (dropdowns is not null)
            WorkbookDropdowns.Apply(workbook, sheet, headers, headerRow, dropdowns);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void SetValue(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null:
                cell.Value = string.Empty;
                break;
            case DateTime date:
                cell.Value = date;
                cell.Style.DateFormat.Format = "dd.MM.yyyy";
                break;
            case DateTimeOffset dateTimeOffset:
                cell.Value = dateTimeOffset.DateTime;
                cell.Style.DateFormat.Format = "dd.MM.yyyy HH:mm";
                break;
            case bool boolean:
                cell.Value = boolean ? "Da" : "Ne";
                break;
            case decimal decimalValue:
                cell.Value = decimalValue;
                cell.Style.NumberFormat.Format = "#,##0.00";
                break;
            case int integer:
                cell.Value = integer;
                break;
            default:
                cell.Value = Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
                break;
        }
    }

    private static string SafeSheetName(string value)
    {
        var invalid = new[] { ':', '\\', '/', '?', '*', '[', ']' };
        var safe = new string(value.Select(character => invalid.Contains(character) ? '-' : character).ToArray());
        return safe.Length > 31 ? safe[..31] : safe;
    }
}
