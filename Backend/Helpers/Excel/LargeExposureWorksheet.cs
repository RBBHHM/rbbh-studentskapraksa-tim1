using ClosedXML.Excel;
using RBBH.ConnectedParties.BL.Services;

namespace RBBH.ConnectedParties.Helpers.Excel;

public sealed record LargeExposureReportRow(string Name, string? CustomerKey, string? GccNumber, LargeExposureResult? Calculation);

public static class LargeExposureWorksheet
{
    public static void Add(XLWorkbook workbook, IReadOnlyCollection<LargeExposureReportRow> rows)
    {
        var ws = workbook.Worksheets.Add("Velika izloženost");
        string[] headers = ["Naziv", "MB", "GCC", "Report date", "40007 (BAM)", "40008 (BAM)", "40009 (BAM)",
            "Osnovni kapital (BAM)", "Izloženost (%)", "Pojedinačna velika izloženost", "GCC neto (BAM)",
            "GCC (%)", "GCC velika izloženost", "Učešće u GCC (%)", "Velika izloženost"];
        for (int i = 0; i < headers.Length; i++) ws.Cell(1, i + 1).Value = headers[i];
        int row = 2;
        foreach (var item in rows)
        {
            ws.Cell(row, 1).Value = item.Name; ws.Cell(row, 2).Value = item.CustomerKey ?? ""; ws.Cell(row, 3).Value = item.GccNumber ?? "";
            if (item.Calculation is { } c)
            {
                ws.Cell(row, 4).Value = c.ReportDate;
                ws.Cell(row, 4).Style.DateFormat.Format = "dd.MM.yyyy";
                Num(5, c.GrossExposure); Num(6, c.ValueAdjustments); Num(7, c.NetExposure); Num(8, c.CoreCapital);
                Num(9, c.Percentage); ws.Cell(row, 10).Value = c.IndividualLarge ? "Da" : "Ne";
                Num(11, c.GroupNetExposure); Num(12, c.GroupPercentage);
                if (c.GroupLarge is { } groupLarge) ws.Cell(row, 13).Value = groupLarge ? "Da" : "Ne";
                Num(14, c.MemberShare); ws.Cell(row, 15).Value = c.IsLargeExposure ? "Da" : "Ne";
            }
            else ws.Cell(row, 15).Value = "Nema obračuna";
            row++;
        }
        ws.Range(1, 1, 1, headers.Length).Style.Font.Bold = true;
        ws.Range(1, 1, 1, headers.Length).Style.Fill.BackgroundColor = XLColor.FromHtml("#FFE600");
        ws.SheetView.FreezeRows(1); ws.RangeUsed()?.SetAutoFilter(); ws.Columns().AdjustToContents(12, 42);
        void Num(int column, decimal? value)
        {
            if (value is null) return;
            ws.Cell(row, column).Value = value.Value;
            ws.Cell(row, column).Style.NumberFormat.Format = "#,##0.00";
        }
    }
}
