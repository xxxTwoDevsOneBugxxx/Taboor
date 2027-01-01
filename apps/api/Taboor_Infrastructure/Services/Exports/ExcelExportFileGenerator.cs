using ClosedXML.Excel;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Services.Exports;

public sealed class ExcelExportFileGenerator(
    IReportLocalizer localizer,
    IPlatformSettingsService? platformSettingsService = null) : IExportFileGenerator
{
    public ExportFormat Format => ExportFormat.Excel;
    public string ContentType => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    public string FileExtension => "xlsx";

    public async Task<byte[]> GenerateAsync(ExportFileDocument document, CancellationToken ct)
    {
        var brandName = localizer.Get("BrandName");
        LocalizationPlatformSettings? loc = null;
        var lang = document.IsRtl ? "ar" : "en";
        if (platformSettingsService is not null)
        {
            var general = await platformSettingsService.GetGeneralSettingsAsync(ct);
            brandName = general.GetPlatformName(lang);
            loc = await platformSettingsService.GetLocalizationSettingsAsync(ct);
        }
        var generatedAtLabel = loc is not null
            ? PlatformFormattingService.FormatDateTime(document.GeneratedAtUtc, loc, lang)
            : $"{document.GeneratedAtUtc:yyyy-MM-dd HH:mm} UTC";

        using var workbook = new XLWorkbook();
        var teal = XLColor.FromHtml("#0D9488");
        var headerBg = XLColor.FromHtml("#F0FDFA");
        var ink = XLColor.FromHtml("#1E293B");

        // 1. Summary Sheet (for CompleteReport or when KPIs exist)
        if (document.Scope == ExportScope.CompleteReport || document.Kpis.Count > 0)
        {
            var summary = workbook.Worksheets.Add(SafeSheetName(localizer.Get("SummarySheet")));
            summary.RightToLeft = document.IsRtl;

            summary.Cell(1, 1).Value = SpreadsheetSanitizer.SanitizeText($"{brandName} — {document.Title}");
            summary.Cell(1, 1).Style.Font.Bold = true;
            summary.Cell(1, 1).Style.Font.FontSize = 16;
            summary.Cell(1, 1).Style.Font.FontColor = teal;

            summary.Cell(2, 1).Value = SpreadsheetSanitizer.SanitizeText(document.Subtitle);
            summary.Cell(3, 1).Value = $"{localizer.Get("DateRange")}: {SpreadsheetSanitizer.SanitizeText(document.DateRangeLabel)}";
            summary.Cell(4, 1).Value = $"{localizer.Get("GeneratedBy")}: {SpreadsheetSanitizer.SanitizeText(document.GeneratedBy)}";
            summary.Cell(5, 1).Value = $"{localizer.Get("GeneratedAt")}: {generatedAtLabel}";

            var rowIdx = 7;
            if (document.Kpis.Count > 0)
            {
                summary.Cell(rowIdx, 1).Value = localizer.Get("SummarySheet");
                summary.Cell(rowIdx, 1).Style.Font.Bold = true;
                summary.Cell(rowIdx, 1).Style.Fill.BackgroundColor = headerBg;
                summary.Cell(rowIdx, 2).Style.Fill.BackgroundColor = headerBg;
                rowIdx++;

                foreach (var kpi in document.Kpis)
                {
                    ct.ThrowIfCancellationRequested();
                    summary.Cell(rowIdx, 1).Value = SpreadsheetSanitizer.SanitizeText(kpi.Label);
                    summary.Cell(rowIdx, 1).Style.Font.Bold = true;
                    summary.Cell(rowIdx, 1).Style.Font.FontColor = ink;
                    if (decimal.TryParse(kpi.Value.Replace(",", "").Replace("EGP", "").Trim(), out var num) && !kpi.Value.Contains('%'))
                    {
                        summary.Cell(rowIdx, 2).Value = num;
                    }
                    else
                    {
                        summary.Cell(rowIdx, 2).Value = SpreadsheetSanitizer.SanitizeText(kpi.Value);
                    }
                    rowIdx++;
                }
            }

            summary.Columns(1, 2).AdjustToContents(12, 60);
        }

        // 2. Detailed Data Sheet
        var details = workbook.Worksheets.Add(SafeSheetName(localizer.Get("DetailsSheet")));
        details.RightToLeft = document.IsRtl;

        for (var c = 0; c < document.Columns.Count; c++)
        {
            var col = document.Columns[c];
            var cell = details.Cell(1, c + 1);
            cell.Value = SpreadsheetSanitizer.SanitizeText(col.Label);
            cell.Style.Font.Bold = true;
            cell.Style.Font.FontColor = XLColor.White;
            cell.Style.Fill.BackgroundColor = teal;
            cell.Style.Alignment.Horizontal = document.IsRtl ? XLAlignmentHorizontalValues.Right : XLAlignmentHorizontalValues.Left;
        }

        var rIdx = 2;
        foreach (var row in document.Rows)
        {
            ct.ThrowIfCancellationRequested();
            for (var c = 0; c < document.Columns.Count; c++)
            {
                var col = document.Columns[c];
                row.TryGetValue(col.Key, out var val);
                var cell = details.Cell(rIdx, c + 1);
                WriteTypedCell(cell, val, col.DataType);
            }
            rIdx++;
        }

        if (document.Columns.Count > 0 && rIdx > 2)
        {
            details.Range(1, 1, rIdx - 1, document.Columns.Count).SetAutoFilter();
        }
        details.SheetView.FreezeRows(1);
        if (document.Columns.Count > 0)
        {
            details.Columns(1, document.Columns.Count).AdjustToContents(10, 50);
        }

        // 3. Charts Data Sheet (when IncludeCharts)
        if (document.IncludeCharts && document.Charts.Count > 0)
        {
            var chartsSheet = workbook.Worksheets.Add(SafeSheetName(localizer.Get("ChartsSheet")));
            chartsSheet.RightToLeft = document.IsRtl;
            var cr = 1;
            foreach (var chart in document.Charts)
            {
                ct.ThrowIfCancellationRequested();
                chartsSheet.Cell(cr, 1).Value = SpreadsheetSanitizer.SanitizeText(chart.Title);
                chartsSheet.Cell(cr, 1).Style.Font.Bold = true;
                chartsSheet.Cell(cr, 1).Style.Font.FontColor = teal;
                cr++;
                foreach (var pt in chart.Points)
                {
                    chartsSheet.Cell(cr, 1).Value = SpreadsheetSanitizer.SanitizeText(pt.Label);
                    chartsSheet.Cell(cr, 2).Value = pt.Value;
                    if (pt.SecondaryValue.HasValue)
                    {
                        chartsSheet.Cell(cr, 3).Value = pt.SecondaryValue.Value;
                    }
                    cr++;
                }
                cr++;
            }
            chartsSheet.Columns(1, 3).AdjustToContents(12, 48);
        }

        using var ms = new MemoryStream();
        workbook.SaveAs(ms);
        return ms.ToArray();
    }

    private static void WriteTypedCell(IXLCell cell, object? val, string dataType)
    {
        if (val is null)
        {
            cell.Value = string.Empty;
            return;
        }

        switch (val)
        {
            case DateTime dt:
                cell.Value = dt;
                cell.Style.DateFormat.Format = "yyyy-mm-dd hh:mm";
                break;
            case DateOnly d:
                cell.Value = d.ToDateTime(TimeOnly.MinValue);
                cell.Style.DateFormat.Format = "yyyy-mm-dd";
                break;
            case int i:
                cell.Value = i;
                cell.Style.NumberFormat.Format = "#,##0";
                break;
            case long l:
                cell.Value = l;
                cell.Style.NumberFormat.Format = "#,##0";
                break;
            case decimal dec:
                cell.Value = dec;
                cell.Style.NumberFormat.Format = dataType == "currency" ? "#,##0.00" : "#,##0.##";
                break;
            case double dbl:
                cell.Value = dbl;
                cell.Style.NumberFormat.Format = "#,##0.##";
                break;
            case bool b:
                cell.Value = b;
                break;
            default:
                cell.Value = SpreadsheetSanitizer.SanitizeText(val.ToString());
                break;
        }
    }

    private static string SafeSheetName(string name)
    {
        var invalid = new[] { '\\', '/', '?', '*', '[', ']', ':' };
        var cleaned = new string(name.Where(c => !invalid.Contains(c)).ToArray()).Trim();
        if (string.IsNullOrWhiteSpace(cleaned)) cleaned = "Sheet";
        return cleaned.Length > 31 ? cleaned[..31] : cleaned;
    }
}
