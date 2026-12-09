using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using RBBH.ConnectedParties.Localization;
using RBBH.ConnectedParties.DL.Persistence;

namespace RBBH.ConnectedParties.Helpers.Excel;

public static class WorkbookDropdowns
{
    private static readonly string[] Residency = ["Rezident", "Nerezident"];
    private static readonly string[] YesNo = ["Da", "Ne"];

    public static async Task<IReadOnlyDictionary<string, IReadOnlyList<string>>> Load(
        ConnectedPartiesDbContext db, CancellationToken ct)
    {
        var choices = new Dictionary<string, IReadOnlyList<string>>
        {
            ["Rezidentnost"] = Residency,
            ["Tip"] = Residency,
            ["Povezano lice s Bankom"] = YesNo,
            ["Pov. lice sa Bankom"] = YesNo,
            ["Velika izloženost"] = YesNo,
            ["Izjava bez članova porodice"] = YesNo,
            ["Članovi porodice"] = YesNo,
            ["Poseban odnos s Bankom"] = YesNo,
            ["Lice u posebnom odnosu sa Bankom"] = YesNo,
            ["Poseban ugovor"] = YesNo,
            ["Malus & Clawback"] = YesNo,
            ["Identifikovani zaposlenik"] = YesNo
        };

        var categories = new[] { "OSNOV_POVEZANOSTI", "OSNOV_POSEBNOG_ODNOSA", "VRSTE_LIMITA" };
        var definitions = await db.CodeListDefinitions.AsNoTracking()
            .Where(item => categories.Contains(item.Name) && item.IsActive)
            .Select(item => item.Name).ToListAsync(ct);
        var rows = await db.CodeLists.AsNoTracking()
            .Where(item => definitions.Contains(item.Definition!.Name) && item.Aktivan)
            .Select(item => new { Category = item.Definition!.Name, item.Kod })
            .ToListAsync(ct);

        foreach (var (category, header) in new[]
        {
            ("OSNOV_POVEZANOSTI", "Osnov povezanosti"),
            ("OSNOV_POSEBNOG_ODNOSA", "Osnov posebnog odnosa"),
            ("VRSTE_LIMITA", "Tip limita")
        })
        {
            if (!definitions.Contains(category)) continue;
            var values = rows.Where(item => item.Category == category)
                .Select(item => item.Kod)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.CurrentCultureIgnoreCase).ToArray();
            if (values.Length > 0) choices[header] = values;
        }
        return choices;
    }

    public static void Apply(XLWorkbook workbook, IXLWorksheet sheet, IReadOnlyList<string> headers,
        int headerRow, IReadOnlyDictionary<string, IReadOnlyList<string>> choices)
    {
        IXLWorksheet? listSheet = null;
        var listColumn = 0;
        var dataRows = Math.Max(ExcelImportSchema.MaximumDataRows,
            (sheet.LastRowUsed()?.RowNumber() ?? headerRow) - headerRow);
        for (var index = 0; index < headers.Count; index++)
        {
            if (!choices.TryGetValue(headers[index], out var values) || values.Count == 0) continue;
            listSheet ??= workbook.Worksheets.Add("_Izbori");
            listColumn++;
            for (var row = 0; row < values.Count; row++)
                listSheet.Cell(row + 1, listColumn).Value = values[row];
            var name = $"Izbor_{listColumn}";
            workbook.DefinedNames.Add(name, listSheet.Range(1, listColumn, values.Count, listColumn));
            var validation = sheet.Range(headerRow + 1, index + 1,
                headerRow + dataRows, index + 1).CreateDataValidation();
            validation.List($"={name}", true);
            validation.InCellDropdown = true;
            validation.ShowInputMessage = true;
            validation.InputTitle = BackendMessages.Display("workbook.dropdown.title", "Izbor vrijednosti");
            validation.InputMessage = BackendMessages.Display("workbook.dropdown.prompt", "Odaberite vrijednost iz padajuće liste.");
            validation.ErrorStyle = XLErrorStyle.Stop;
            validation.ShowErrorMessage = true;
            validation.ErrorTitle = BackendMessages.Display("workbook.dropdown.error-title", "Neispravna vrijednost");
            validation.ErrorMessage = BackendMessages.Display("workbook.dropdown.error-message", "Odaberite vrijednost iz liste.");
            validation.IgnoreBlanks = true;
            sheet.Cell(headerRow, index + 1).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFD24D");
        }
        if (listSheet is not null) listSheet.Visibility = XLWorksheetVisibility.VeryHidden;
    }
}
