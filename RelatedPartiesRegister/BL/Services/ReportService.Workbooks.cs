using ClosedXML.Excel;
using RBBH.ConnectedParties.BL.ServiceInterfaces;
using RBBH.ConnectedParties.DL.DTO.Report;
using RBBH.ConnectedParties.DL.Entities.Report;
using RBBH.ConnectedParties.DL.Persistence;
using RBBH.ConnectedParties.Exceptions;
using RBBH.ConnectedParties.Helpers.Excel;
using Microsoft.EntityFrameworkCore;
using System.Text.Json;
using System.Data;
using System.Globalization;
using Microsoft.Data.SqlClient;
using RBBH.ConnectedParties.DL.Entities.RelatedPersons;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Authorization;
using RBBH.ConnectedParties.Helpers.Constants;

namespace RBBH.ConnectedParties.BL.Services;

public partial class ReportService
{
    private static string ReportWorksheetName(string key, string fallback)
    {
        var name = BackendMessages.Message(key).Trim();
        return name.Length is > 0 and <= 31 && name.IndexOfAny(['[', ']', ':', '*', '?', '/', '\\']) < 0 &&
            !name.StartsWith('\'') && !name.EndsWith('\'') ? name : fallback;
    }

    private static byte[] CreateDailyFinanceWorkbook(DailyFinanceSnapshot daily)
    {
        using var workbook = new XLWorkbook();
        var sheet = workbook.Worksheets.Add(ReportWorksheetName("workbook.reports.daily.sheet", "Dnevni izvještaj"));
        sheet.Style.Font.FontName = "Amalia";
        sheet.Cell(1, 1).Value = BackendMessages.Message("workbook.reports.daily.title", daily.Date);
        sheet.Range(1, 1, 1, 7).Merge().Style.Font.Bold = true;
        sheet.Cell(2, 1).Value = BackendMessages.Message("workbook.reports.daily.summary",
            daily.RegistryClients, daily.Parties.Select(row => (row.Type, row.Customer)).Distinct().Count());
        sheet.Range(2, 1, 2, 7).Merge();

        string[] headers = [
            BackendMessages.Message("workbook.reports.person-type"), BackendMessages.Message("workbook.reports.identifier"),
            BackendMessages.Message("workbook.reports.name"), BackendMessages.Message("workbook.reports.account"),
            BackendMessages.Message("workbook.reports.balance"), BackendMessages.Message("workbook.reports.off-balance"),
            BackendMessages.Message("workbook.reports.total")
        ];
        for (var index = 0; index < headers.Length; index++)
            sheet.Cell(3, index + 1).Value = headers[index];
        sheet.Range(3, 1, 3, headers.Length).Style.Font.Bold = true;
        for (var index = 0; index < daily.Parties.Count; index++)
        {
            var item = daily.Parties[index];
            var row = index + 4;
            sheet.Cell(row, 1).Value = BackendMessages.Message(item.Type == "FL" ? "workbook.reports.physical" : "workbook.reports.legal");
            sheet.Cell(row, 2).Value = item.Customer;
            sheet.Cell(row, 3).Value = item.Name;
            sheet.Cell(row, 4).Value = item.Party;
            sheet.Cell(row, 5).Value = item.Balance;
            sheet.Cell(row, 6).Value = item.OffBalance;
            sheet.Cell(row, 7).Value = item.Balance + item.OffBalance;
        }
        if (daily.Parties.Count > 0)
        {
            sheet.Range(4, 5, daily.Parties.Count + 3, 7).Style.NumberFormat.Format = "#,##0.00";
            sheet.Range(3, 1, daily.Parties.Count + 3, 7).SetAutoFilter();
        }
        sheet.Columns(1, 7).AdjustToContents();
        sheet.SheetView.FreezeRows(3);
        WorkbookDropdowns.Apply(workbook, sheet, headers, 3, ReportPersonTypeDropdown(headers[0]));
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }


    private static byte[] CreateInternalFinanceWorkbook(MonthlyPartySnapshot snapshot, bool daily)
    {
        using var workbook = new XLWorkbook();
        var name = daily ? ReportWorksheetName("workbook.reports.daily.sheet", "Dnevni izvještaj")
            : ReportWorksheetName("workbook.reports.monthly.sheet", "Interni mjesečni izvještaj");
        var sheet = workbook.Worksheets.Add(name);
        sheet.Style.Font.FontName = "Amalia";
        // MCH "primjer" V/W differ from stored V2 indices. Keep persisted arrays compatible.
        var order = Enumerable.Range(0, InternalMonthlyMetrics.Length).ToArray();
        (order[20], order[21]) = (order[21], order[20]);
        var lastMetric = InternalMonthlyMetrics.Length + 1;
        string[] headers =
        [
            "Datum", .. order.Select(index => InternalMonthlyMetrics[index].Header),
            BackendMessages.Message("workbook.reports.person-type"),
            BackendMessages.Message("workbook.reports.identifier"),
            BackendMessages.Message("workbook.reports.name"),
            BackendMessages.Message("workbook.reports.account")
        ];
        var title = sheet.Range(1, 1, 1, headers.Length).Merge();
        title.FirstCell().Value = name;
        title.Style.Fill.BackgroundColor = XLColor.FromHtml("#1B1B1B");
        title.Style.Font.FontColor = XLColor.White;
        title.Style.Font.FontSize = 20;
        title.Style.Font.Bold = true;
        sheet.Row(1).Height = 38;
        for (var index = 0; index < headers.Length; index++)
            sheet.Cell(2, index + 1).Value = headers[index];
        var header = sheet.Range(2, 1, 2, headers.Length);
        header.Style.Font.Bold = true;
        header.Style.Alignment.WrapText = true;
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        sheet.Row(2).Height = 32;
        sheet.Column(1).Width = 14;
        for (var column = 2; column <= lastMetric; column++)
            sheet.Column(column).Width = 21;
        sheet.Column(lastMetric + 1).Width = 18;
        sheet.Column(lastMetric + 2).Width = 25;
        sheet.Column(lastMetric + 3).Width = 36;
        sheet.Column(lastMetric + 4).Width = 20;
        for (var index = 0; index < snapshot.Parties.Count; index++)
        {
            var item = snapshot.Parties[index];
            var row = index + 3;
            sheet.Cell(row, 1).Value = snapshot.Date;
            for (var metric = 0; metric < InternalMonthlyMetrics.Length; metric++)
                sheet.Cell(row, metric + 2).Value = item.Amounts[order[metric]];

            sheet.Cell(row, lastMetric + 1).Value = BackendMessages.Message(item.Type == "FL" ? "workbook.reports.physical" : "workbook.reports.legal");
            sheet.Cell(row, lastMetric + 2).Value = item.Customer;
            sheet.Cell(row, lastMetric + 3).Value = item.Name;
            sheet.Cell(row, lastMetric + 4).Value = string.IsNullOrWhiteSpace(item.Party)
                ? BackendMessages.Message("workbook.reports.no-account") : item.Party;
        }
        if (snapshot.Parties.Count > 0)
        {
            var lastRow = snapshot.Parties.Count + 2;
            sheet.Range(3, 1, lastRow, 1).Style.DateFormat.Format = "dd.mm.yyyy.";
            sheet.Range(3, 2, lastRow, lastMetric).Style.NumberFormat.Format = "#,##0.00";
            sheet.Range(2, 1, lastRow, headers.Length).SetAutoFilter();
        }
        sheet.SheetView.FreezeRows(2);
        WorkbookDropdowns.Apply(workbook, sheet, headers, 2, ReportPersonTypeDropdown(headers[lastMetric]));
        using var output = new MemoryStream();
        workbook.SaveAs(output);
        return output.ToArray();
    }

    private static IReadOnlyDictionary<string, IReadOnlyList<string>> ReportPersonTypeDropdown(string header) =>
        new Dictionary<string, IReadOnlyList<string>>
        {
            [header] = [BackendMessages.Message("workbook.reports.physical"), BackendMessages.Message("workbook.reports.legal")]
        };

    private async Task<byte[]> BuildLimitsExcel(List<LimitExportRow> rows) =>
        RegistryExcelExporter.Create(
            "Limiti",
            ["Naziv", "Rezidentnost", "FBA ID", "Porezni broj", "Matični broj", "Matbroj", "Tip limita", "Odobreni limit", "Maksimalna očekivana utilizacija", "Rok očekivane utilizacije", "Komentar", "Regulatorni kapital", "Osnovni kapital"],
            rows.Select(r => (IReadOnlyList<object?>)
            [r.Naziv, r.IsResident ? "Rezident" : "Nerezident", r.FbaId, r.TaxNumber, r.MaticniBroj, r.Matbroj, r.TipLimita, r.OdobreniLimit, r.MaksimalnaOcekivanaUtilizacija, r.RokOcekivaneUtilizacije, r.Komentar, r.RegulatorniKapital, r.OsnovniKapital]),
            includeTitle: true,
            dropdowns: await WorkbookDropdowns.Load(_context, Cancellation));

    private static byte[] GenerateExposureExcel(List<ExposureSnapshotRow> rows, bool isFinrep, string sheetTitle)
    {
        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("Izvještaj");
        ws.Style.Font.FontName = "Amalia";

        ws.Cell(1, 1).Value = sheetTitle;
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontName = "Amalia";
        ws.Cell(1, 1).Style.Font.FontSize = 20;
        ws.Cell(1, 1).Style.Font.FontColor = XLColor.FromArgb(0x18, 0x18, 0x18);
        ws.Cell(1, 1).Style.Fill.BackgroundColor = XLColor.FromArgb(0xFF, 0xE6, 0x00);
        ws.Row(1).Height = 34;
        var columnCount = isFinrep ? 10 : 7;
        ws.Range(1, 1, 1, columnCount).Merge();

        ws.Cell(2, 1).Value = BackendMessages.Message("workbook.generated.at", DateTime.Now);
        ws.Cell(2, 1).Style.Font.Italic = true;
        ws.Cell(2, 1).Style.Font.FontName = "Amalia";
        ws.Cell(2, 1).Style.Font.FontColor = XLColor.FromArgb(0x55, 0x55, 0x55);
        ws.Range(2, 1, 2, columnCount).Merge();

        string[] headers =
        [
            "Naziv", "Limit izloženosti", "Trenutna izloženost", "Valuta",
            "Regulatorni kapital", "Osnovni kapital", "Kreirao"
        ];

        if (isFinrep)
        {
            headers[2] = "Regulatorno izvještavanje";
            headers = [.. headers, "Matbroj", "Bilans_exponiranost_bez_Ulaganja_sredstava_poreza", "VB_Ukupno"];
        }

        for (int i = 0; i < headers.Length; i++)
        {
            var cell = ws.Cell(3, i + 1);
            cell.Value = headers[i];
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontName = "Amalia";
            cell.Style.Fill.BackgroundColor = XLColor.FromArgb(0x1A, 0x1A, 0x1A);
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        }
        ws.Row(3).Height = 26;

        for (int i = 0; i < rows.Count; i++)
        {
            var r = rows[i];
            var row = 4 + i;
            var bg = i % 2 == 0 ? XLColor.White : XLColor.FromArgb(0xF5, 0xF5, 0xF5);
            var breachedBg = XLColor.FromArgb(0xFF, 0xEB, 0xEB);
            var rowBg = r.IsLimitBreached ? breachedBg : bg;

            ws.Cell(row, 1).Value = r.Naziv;
            SetNum(ws.Cell(row, 2), r.ExposureLimit, rowBg);
            SetNum(ws.Cell(row, 3), r.CurrentExposure, rowBg);
            ws.Cell(row, 4).Value = r.Currency;
            SetNum(ws.Cell(row, 5), r.RegulatoryCapital, rowBg);
            SetNum(ws.Cell(row, 6), r.CoreCapital, rowBg);
            ws.Cell(row, 7).Value = r.CreatedBy;

            if (isFinrep)
            {
                ws.Cell(row, 8).Value = r.Matbroj;
                if (r.BalanceExposure is { } balance) SetNum(ws.Cell(row, 9), balance, rowBg);
                if (r.OffBalanceExposure is { } offBalance) SetNum(ws.Cell(row, 10), offBalance, rowBg);
            }

            for (int c = 1; c <= columnCount; c++)
            {
                ws.Cell(row, c).Style.Font.FontName = "Amalia";
                if (c is not (2 or 3 or 5 or 6))
                    ws.Cell(row, c).Style.Fill.BackgroundColor = rowBg;
            }
        }

        var tableRange = ws.Range(3, 1, Math.Max(3, 3 + rows.Count), columnCount);
        tableRange.Style.Border.InsideBorder = XLBorderStyleValues.Hair;
        tableRange.Style.Border.InsideBorderColor = XLColor.FromArgb(0xDD, 0xDD, 0xDD);
        tableRange.Style.Border.OutsideBorder = XLBorderStyleValues.Thin;
        tableRange.SetAutoFilter();
        ws.Columns().AdjustToContents();
        ws.Columns(1, columnCount).Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
        ws.Column(1).Width = Math.Max(ws.Column(1).Width, 28);
        ws.SheetView.FreezeRows(3);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    private static void SetNum(IXLCell cell, decimal value, XLColor bg)
    {
        cell.Value = value;
        cell.Style.NumberFormat.Format = "#,##0.00";
        cell.Style.Fill.BackgroundColor = bg;
    }

    // DataSnapshot can hold a large historical JSON payload. Project only
    // summary columns in SQL; loading the entity here would transfer all
    // snapshot bytes for every item on the report list.
}
