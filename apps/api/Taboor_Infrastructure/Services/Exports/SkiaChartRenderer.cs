using SkiaSharp;
using SkiaSharp.HarfBuzz;
using Taboor_Application.Features.Exports.Common;

namespace Taboor_Infrastructure.Services.Exports;

/// <summary>
/// Shared SkiaSharp + HarfBuzz rendering helper for Arabic/English RTL/LTR text shaping
/// and vector chart rendering (used by both PDF generation and Word PNG chart embedding).
/// </summary>
public static class SkiaChartRenderer
{
    private static readonly Lazy<SKTypeface> ArabicCapableTypeface = new(() =>
    {
        string[] candidates = ["Segoe UI", "Tahoma", "Arial", "DejaVu Sans", "Liberation Sans"];
        foreach (var name in candidates)
        {
            var tf = SKTypeface.FromFamilyName(name);
            if (tf is not null && tf.FamilyName.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return tf;
            }
        }
        return SKTypeface.Default;
    });

    private static readonly Lazy<SKTypeface> BoldTypeface = new(() =>
        SKTypeface.FromFamilyName(ArabicCapableTypeface.Value.FamilyName, SKFontStyle.Bold) ?? ArabicCapableTypeface.Value);

    public static SKTypeface GetTypeface() => ArabicCapableTypeface.Value;

    public static void DrawShapedText(
        SKCanvas canvas,
        string text,
        float x,
        float y,
        float fontSize,
        SKColor color,
        bool isBold = false,
        bool rightAlign = false,
        float? maxWidth = null)
    {
        if (string.IsNullOrEmpty(text)) return;

        var tf = isBold ? BoldTypeface.Value : GetTypeface();

        using var font = new SKFont(tf, fontSize);
        using var paint = new SKPaint { Color = color, IsAntialias = true };

        var displayText = text;
        if (maxWidth.HasValue && maxWidth.Value > 10)
        {
            while (displayText.Length > 3 && font.MeasureText(displayText) > maxWidth.Value)
            {
                displayText = displayText[..^4] + "…";
            }
        }

        using var shaper = new SKShaper(tf);
        var runs = SplitBidiRuns(displayText, rightAlign);

        if (rightAlign)
        {
            var cursorX = x;
            foreach (var run in runs)
            {
                var w = font.MeasureText(run.Text);
                var drawX = cursorX - w;
                if (run.IsArabic)
                {
                    canvas.DrawShapedText(shaper, run.Text, drawX, y, font, paint);
                }
                else
                {
                    canvas.DrawText(run.Text, drawX, y, SKTextAlign.Left, font, paint);
                }
                cursorX -= w;
            }
        }
        else
        {
            var cursorX = x;
            foreach (var run in runs)
            {
                var w = font.MeasureText(run.Text);
                if (run.IsArabic)
                {
                    canvas.DrawShapedText(shaper, run.Text, cursorX, y, font, paint);
                }
                else
                {
                    canvas.DrawText(run.Text, cursorX, y, SKTextAlign.Left, font, paint);
                }
                cursorX += w;
            }
        }
    }

    private static bool IsArabicChar(char c) =>
        (c >= '\u0600' && c <= '\u06FF') ||
        (c >= '\u0750' && c <= '\u077F') ||
        (c >= '\u08A0' && c <= '\u08FF') ||
        (c >= '\uFB50' && c <= '\uFDFF') ||
        (c >= '\uFE70' && c <= '\uFEFF');

    private static bool IsLtrStrongChar(char c) =>
        (c >= 'A' && c <= 'Z') ||
        (c >= 'a' && c <= 'z') ||
        (c >= '0' && c <= '9');

    private static List<(string Text, bool IsArabic)> SplitBidiRuns(string text, bool baseRtl)
    {
        var runs = new List<(string Text, bool IsArabic)>();
        if (string.IsNullOrEmpty(text)) return runs;

        var currentIsArabic = baseRtl;
        var hasSet = false;
        var start = 0;

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            bool charIsArabic;
            if (IsArabicChar(ch))
            {
                charIsArabic = true;
            }
            else if (IsLtrStrongChar(ch))
            {
                charIsArabic = false;
            }
            else
            {
                // Neutral char (space, punctuation): keep in current run unless next strong char switches
                continue;
            }

            if (!hasSet)
            {
                currentIsArabic = charIsArabic;
                hasSet = true;
            }
            else if (charIsArabic != currentIsArabic)
            {
                // Trim trailing neutral whitespace onto its own boundary or keep with current run
                var segment = text[start..i];
                if (segment.Length > 0)
                {
                    runs.Add((segment, currentIsArabic));
                }
                start = i;
                currentIsArabic = charIsArabic;
            }
        }

        if (start < text.Length)
        {
            runs.Add((text[start..], hasSet ? currentIsArabic : baseRtl));
        }

        return runs;
    }

    public static byte[] RenderChartPng(ExportChartSeriesData chart, bool isRtl, int width = 760, int height = 300)
    {
        using var surface = SKSurface.Create(new SKImageInfo(width, height));
        var canvas = surface.Canvas;
        canvas.Clear(SKColors.White);
        DrawChart(canvas, chart, new SKRect(12, 12, width - 12, height - 12), isRtl);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 95);
        return data.ToArray();
    }

    public static void DrawChart(SKCanvas canvas, ExportChartSeriesData chart, SKRect bounds, bool isRtl)
    {
        using var borderPaint = new SKPaint
        {
            Color = SKColor.Parse("#E2E8F0"),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1,
            IsAntialias = true
        };
        using var bgPaint = new SKPaint { Color = SKColor.Parse("#FFFDF9"), Style = SKPaintStyle.Fill };
        canvas.DrawRoundRect(bounds, 8, 8, bgPaint);
        canvas.DrawRoundRect(bounds, 8, 8, borderPaint);

        var titleX = isRtl ? bounds.Right - 14 : bounds.Left + 14;
        DrawShapedText(canvas, chart.Title, titleX, bounds.Top + 22, 12, SKColor.Parse("#0F172A"), isBold: true, rightAlign: isRtl, maxWidth: bounds.Width - 28);

        var points = chart.Points.Take(12).ToList();
        if (points.Count == 0) return;

        var plot = new SKRect(bounds.Left + 18, bounds.Top + 36, bounds.Right - 18, bounds.Bottom - 26);
        var minVal = Math.Min(0m, points.Min(p => Math.Min(p.Value, p.SecondaryValue ?? 0m)));
        var maxVal = Math.Max(0m, points.Max(p => Math.Max(p.Value, p.SecondaryValue ?? 0m)));
        if (maxVal <= minVal) maxVal = minVal + 1m;
        var span = maxVal - minVal;
        var zeroY = plot.Bottom - (float)((0m - minVal) / span) * plot.Height;
        var teal = SKColor.Parse("#0D9488");
        var amber = SKColor.Parse("#D97706");
        var rose = SKColor.Parse("#E11D48");

        if (minVal < 0m)
        {
            using var zeroPaint = new SKPaint { Color = SKColor.Parse("#94A3B8"), StrokeWidth = 1f, Style = SKPaintStyle.Stroke };
            canvas.DrawLine(plot.Left, zeroY, plot.Right, zeroY, zeroPaint);
        }

        if (chart.ChartType == "line")
        {
            using var linePaint = new SKPaint { Color = teal, StrokeWidth = 2.5f, Style = SKPaintStyle.Stroke, IsAntialias = true };
            using var dotPaint = new SKPaint { Color = teal, Style = SKPaintStyle.Fill, IsAntialias = true };
            using var negDotPaint = new SKPaint { Color = rose, Style = SKPaintStyle.Fill, IsAntialias = true };
            var step = points.Count > 1 ? plot.Width / (points.Count - 1) : plot.Width;
            var path = new SKPath();
            for (var i = 0; i < points.Count; i++)
            {
                var px = plot.Left + i * step;
                var py = plot.Bottom - (float)((points[i].Value - minVal) / span) * plot.Height;
                if (i == 0) path.MoveTo(px, py);
                else path.LineTo(px, py);
                canvas.DrawCircle(px, py, 3.2f, points[i].Value < 0m ? negDotPaint : dotPaint);
            }
            canvas.DrawPath(path, linePaint);
        }
        else
        {
            using var barPaint = new SKPaint { Color = teal, Style = SKPaintStyle.Fill, IsAntialias = true };
            using var negBarPaint = new SKPaint { Color = rose, Style = SKPaintStyle.Fill, IsAntialias = true };
            using var secPaint = new SKPaint { Color = amber, Style = SKPaintStyle.Fill, IsAntialias = true };
            var slotW = plot.Width / points.Count;
            var barW = Math.Max(8f, Math.Min(34f, slotW * 0.55f));
            for (var i = 0; i < points.Count; i++)
            {
                var cx = plot.Left + i * slotW + slotW / 2f;
                var valY = plot.Bottom - (float)((points[i].Value - minVal) / span) * plot.Height;
                var barRect = points[i].Value >= 0m
                    ? new SKRect(cx - barW / 2f, valY, cx + barW / 2f, zeroY)
                    : new SKRect(cx - barW / 2f, zeroY, cx + barW / 2f, valY);
                canvas.DrawRoundRect(barRect, 3, 3, points[i].Value >= 0m ? barPaint : negBarPaint);
                if (points[i].SecondaryValue.HasValue)
                {
                    var secVal = points[i].SecondaryValue!.Value;
                    var secY = plot.Bottom - (float)((secVal - minVal) / span) * plot.Height;
                    var secRect = secVal >= 0m
                        ? new SKRect(cx + 2, secY, cx + barW / 2f + 4, zeroY)
                        : new SKRect(cx + 2, zeroY, cx + barW / 2f + 4, secY);
                    canvas.DrawRoundRect(secRect, 3, 3, secPaint);
                }
                DrawShapedText(canvas, points[i].Label, cx - barW / 2f, plot.Bottom + 14, 8, SKColor.Parse("#475569"), maxWidth: slotW - 4);
            }
        }
    }
}
