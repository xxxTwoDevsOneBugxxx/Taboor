using SkiaSharp;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Services.Exports;

public sealed class PdfExportFileGenerator(
    IReportLocalizer localizer,
    IPlatformSettingsService? platformSettingsService = null) : IExportFileGenerator
{
    public const int MaxPdfRows = 2000;

    public ExportFormat Format => ExportFormat.Pdf;
    public string ContentType => "application/pdf";
    public string FileExtension => "pdf";

    public async Task<byte[]> GenerateAsync(ExportFileDocument document, CancellationToken ct)
    {
        var brandName = await ResolveBrandNameAsync(document.IsRtl, ct);
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;
        var lang = document.IsRtl ? "ar" : "en";
        var generatedAtLabel = loc is not null
            ? PlatformFormattingService.FormatDateTime(document.GeneratedAtUtc, loc, lang)
            : $"{document.GeneratedAtUtc:yyyy-MM-dd HH:mm} UTC";

        using var ms = new MemoryStream();
        using var pdf = SKDocument.CreatePdf(ms);

        var landscape = document.Columns.Count > 5;
        float pageW = landscape ? 842f : 595f;
        float pageH = landscape ? 595f : 842f;
        const float margin = 36f;
        var contentW = pageW - margin * 2;
        var isRtl = document.IsRtl;

        var teal = SKColor.Parse("#0D9488");
        var ink = SKColor.Parse("#0F172A");
        var muted = SKColor.Parse("#475569");
        var border = SKColor.Parse("#E2E8F0");
        var cream = SKColor.Parse("#F8FAFC");

        var rowsToRender = document.Rows;
        var colCount = Math.Max(1, document.Columns.Count);
        var colW = contentW / colCount;
        const float rowH = 22f;

        int pageNum = 0;
        var canvas = StartNewPage(pdf, pageW, pageH, margin, ++pageNum, document, localizer, brandName, generatedAtLabel, teal, ink, muted);
        float y = margin + 78f;

        // KPI Summary Cards
        if (document.Kpis.Count > 0)
        {
            var kpiCols = Math.Min(3, document.Kpis.Count);
            var cardW = (contentW - (kpiCols - 1) * 10f) / kpiCols;
            const float cardH = 44f;
            using var cardBg = new SKPaint { Color = cream, Style = SKPaintStyle.Fill };
            using var cardBorder = new SKPaint { Color = border, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };

            for (var i = 0; i < document.Kpis.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var colIdx = i % kpiCols;
                if (i > 0 && colIdx == 0) y += cardH + 8f;
                if (y + cardH > pageH - margin - 24f)
                {
                    DrawFooter(canvas, pageW, pageH, margin, pageNum, brandName, muted, loc);
                    pdf.EndPage();
                    canvas = StartNewPage(pdf, pageW, pageH, margin, ++pageNum, document, localizer, brandName, generatedAtLabel, teal, ink, muted);
                    y = margin + 78f;
                }

                var cx = isRtl
                    ? pageW - margin - (colIdx + 1) * cardW - colIdx * 10f
                    : margin + colIdx * (cardW + 10f);

                var rect = new SKRect(cx, y, cx + cardW, y + cardH);
                canvas.DrawRoundRect(rect, 6, 6, cardBg);
                canvas.DrawRoundRect(rect, 6, 6, cardBorder);

                var tx = isRtl ? rect.Right - 10f : rect.Left + 10f;
                var kpiValueText = loc is not null
                    ? PlatformFormattingService.ApplyNumeralSystem(document.Kpis[i].Value, loc.NumeralSystem)
                    : document.Kpis[i].Value;
                SkiaChartRenderer.DrawShapedText(canvas, document.Kpis[i].Label, tx, rect.Top + 16f, 9f, muted, rightAlign: isRtl, maxWidth: cardW - 20f);
                SkiaChartRenderer.DrawShapedText(canvas, kpiValueText, tx, rect.Top + 34f, 12f, ink, isBold: true, rightAlign: isRtl, maxWidth: cardW - 20f);
            }
            y += cardH + 16f;
        }

        // Charts (when IncludeCharts)
        if (document.IncludeCharts && document.Charts.Count > 0)
        {
            const float chartH = 155f;
            foreach (var chart in document.Charts.Take(4))
            {
                ct.ThrowIfCancellationRequested();
                if (y + chartH > pageH - margin - 24f)
                {
                    DrawFooter(canvas, pageW, pageH, margin, pageNum, brandName, muted, loc);
                    pdf.EndPage();
                    canvas = StartNewPage(pdf, pageW, pageH, margin, ++pageNum, document, localizer, brandName, generatedAtLabel, teal, ink, muted);
                    y = margin + 78f;
                }
                SkiaChartRenderer.DrawChart(canvas, chart, new SKRect(margin, y, pageW - margin, y + chartH), isRtl);
                y += chartH + 12f;
            }
        }

        // Data Table
        if (document.Columns.Count > 0)
        {
            if (y + rowH * 2 > pageH - margin - 24f)
            {
                DrawFooter(canvas, pageW, pageH, margin, pageNum, brandName, muted, loc);
                pdf.EndPage();
                canvas = StartNewPage(pdf, pageW, pageH, margin, ++pageNum, document, localizer, brandName, generatedAtLabel, teal, ink, muted);
                y = margin + 78f;
            }

            DrawTableHeader(canvas, document.Columns, margin, pageW, y, colW, rowH, isRtl, teal);
            y += rowH;

            using var zebraPaint = new SKPaint { Color = cream, Style = SKPaintStyle.Fill };
            using var rowLinePaint = new SKPaint { Color = border, Style = SKPaintStyle.Stroke, StrokeWidth = 0.7f };

            for (var r = 0; r < rowsToRender.Count; r++)
            {
                ct.ThrowIfCancellationRequested();
                if (y + rowH > pageH - margin - 24f)
                {
                    DrawFooter(canvas, pageW, pageH, margin, pageNum, brandName, muted, loc);
                    pdf.EndPage();
                    canvas = StartNewPage(pdf, pageW, pageH, margin, ++pageNum, document, localizer, brandName, generatedAtLabel, teal, ink, muted);
                    y = margin + 78f;
                    DrawTableHeader(canvas, document.Columns, margin, pageW, y, colW, rowH, isRtl, teal);
                    y += rowH;
                }

                if (r % 2 == 1)
                {
                    canvas.DrawRect(margin, y, contentW, rowH, zebraPaint);
                }

                var row = rowsToRender[r];
                for (var c = 0; c < document.Columns.Count; c++)
                {
                    var col = document.Columns[c];
                    row.TryGetValue(col.Key, out var val);
                    var text = FormatPdfCell(val, loc, lang);
                    var cellX = isRtl
                        ? pageW - margin - c * colW - 6f
                        : margin + c * colW + 6f;
                    SkiaChartRenderer.DrawShapedText(canvas, text, cellX, y + 15f, 8.5f, ink, rightAlign: isRtl, maxWidth: colW - 12f);
                }
                canvas.DrawLine(margin, y + rowH, pageW - margin, y + rowH, rowLinePaint);
                y += rowH;
            }
        }

        DrawFooter(canvas, pageW, pageH, margin, pageNum, brandName, muted, loc);
        pdf.EndPage();
        pdf.Close();
        return ms.ToArray();
    }

    private async Task<string> ResolveBrandNameAsync(bool isRtl, CancellationToken ct)
    {
        if (platformSettingsService is not null)
        {
            var general = await platformSettingsService.GetGeneralSettingsAsync(ct);
            return general.GetPlatformName(isRtl ? "ar" : "en");
        }

        return localizer.Get("BrandName");
    }

    private static SKCanvas StartNewPage(
        SKDocument pdf,
        float pageW,
        float pageH,
        float margin,
        int pageNum,
        ExportFileDocument doc,
        IReportLocalizer localizer,
        string brandName,
        string generatedAtLabel,
        SKColor teal,
        SKColor ink,
        SKColor muted)
    {
        var canvas = pdf.BeginPage(pageW, pageH);
        canvas.Clear(SKColors.White);

        var isRtl = doc.IsRtl;
        var anchorX = isRtl ? pageW - margin : margin;

        // Brand bar
        using var barPaint = new SKPaint { Color = teal, Style = SKPaintStyle.Fill };
        canvas.DrawRect(0, 0, pageW, 6f, barPaint);

        SkiaChartRenderer.DrawShapedText(canvas, $"{brandName} — {doc.Title}", anchorX, margin + 16f, 15f, teal, isBold: true, rightAlign: isRtl, maxWidth: pageW - margin * 2);
        SkiaChartRenderer.DrawShapedText(canvas, doc.Subtitle, anchorX, margin + 34f, 10f, ink, rightAlign: isRtl, maxWidth: pageW - margin * 2);
        var meta = $"{localizer.Get("DateRange")}: {doc.DateRangeLabel}  |  {localizer.Get("GeneratedBy")}: {doc.GeneratedBy}  |  {generatedAtLabel}";
        SkiaChartRenderer.DrawShapedText(canvas, meta, anchorX, margin + 50f, 8.5f, muted, rightAlign: isRtl, maxWidth: pageW - margin * 2);

        using var divider = new SKPaint { Color = SKColor.Parse("#CBD5E1"), StrokeWidth = 1 };
        canvas.DrawLine(margin, margin + 62f, pageW - margin, margin + 62f, divider);
        return canvas;
    }

    private static void DrawTableHeader(
        SKCanvas canvas,
        IReadOnlyList<ExportColumnDefinition> columns,
        float margin,
        float pageW,
        float y,
        float colW,
        float rowH,
        bool isRtl,
        SKColor teal)
    {
        using var hdrPaint = new SKPaint { Color = teal, Style = SKPaintStyle.Fill };
        canvas.DrawRect(margin, y, pageW - margin * 2, rowH, hdrPaint);

        for (var c = 0; c < columns.Count; c++)
        {
            var cellX = isRtl
                ? pageW - margin - c * colW - 6f
                : margin + c * colW + 6f;
            SkiaChartRenderer.DrawShapedText(canvas, columns[c].Label, cellX, y + 15f, 9f, SKColors.White, isBold: true, rightAlign: isRtl, maxWidth: colW - 12f);
        }
    }

    private static void DrawFooter(SKCanvas canvas, float pageW, float pageH, float margin, int pageNum, string brandName, SKColor muted, LocalizationPlatformSettings? loc = null)
    {
        var y = pageH - margin + 12f;
        var pageLabel = loc is not null
            ? PlatformFormattingService.ApplyNumeralSystem($"{pageNum}", loc.NumeralSystem)
            : $"{pageNum}";
        SkiaChartRenderer.DrawShapedText(canvas, brandName, margin, y, 8f, muted);
        SkiaChartRenderer.DrawShapedText(canvas, pageLabel, pageW - margin, y, 8f, muted, rightAlign: true);
    }

    private static string FormatPdfCell(object? val, LocalizationPlatformSettings? loc, string lang) => val switch
    {
        null => "—",
        DateTime dt => loc is not null
            ? PlatformFormattingService.FormatDateTime(dt, loc, lang)
            : dt.ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture),
        DateOnly d => loc is not null
            ? PlatformFormattingService.FormatDate(d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), loc, lang)
            : d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
        decimal dec => loc is not null
            ? PlatformFormattingService.FormatNumber(dec, loc, lang, 2)
            : dec.ToString("N2", System.Globalization.CultureInfo.InvariantCulture),
        int i => loc is not null
            ? PlatformFormattingService.FormatNumber(i, loc, lang, 0)
            : i.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
        long l => loc is not null
            ? PlatformFormattingService.FormatNumber(l, loc, lang, 0)
            : l.ToString("N0", System.Globalization.CultureInfo.InvariantCulture),
        _ => val.ToString() ?? "—"
    };
}
