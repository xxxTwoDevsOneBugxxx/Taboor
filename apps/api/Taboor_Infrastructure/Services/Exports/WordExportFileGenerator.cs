using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Settings.General;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;

namespace Taboor_Infrastructure.Services.Exports;

public sealed class WordExportFileGenerator(
    IReportLocalizer localizer,
    IPlatformSettingsService? platformSettingsService = null) : IExportFileGenerator
{
    public const int MaxWordRows = 2000;

    public ExportFormat Format => ExportFormat.Word;
    public string ContentType => "application/vnd.openxmlformats-officedocument.wordprocessingml.document";
    public string FileExtension => "docx";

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

        using var ms = new MemoryStream();
        using (var wordDoc = WordprocessingDocument.Create(ms, WordprocessingDocumentType.Document, true))
        {
            var mainPart = wordDoc.AddMainDocumentPart();
            mainPart.Document = new Document();
            var body = mainPart.Document.AppendChild(new Body());

            var isRtl = document.IsRtl;

            // Header & Footer with page numbers
            var headerPart = mainPart.AddNewPart<HeaderPart>();
            headerPart.Header = new Header(CreateParagraph(
                $"{brandName} — {document.Title}", isRtl, bold: true, colorHex: "0D9488", fontSizeHalfPt: "18"));

            var footerPart = mainPart.AddNewPart<FooterPart>();
            footerPart.Footer = CreatePageNumberFooter(brandName, isRtl);

            // Title & Metadata
            body.AppendChild(CreateParagraph(document.Title, isRtl, bold: true, colorHex: "0D9488", fontSizeHalfPt: "32"));
            body.AppendChild(CreateParagraph(document.Subtitle, isRtl, bold: false, colorHex: "334155", fontSizeHalfPt: "22"));
            body.AppendChild(CreateParagraph(
                $"{localizer.Get("DateRange")}: {document.DateRangeLabel} | {localizer.Get("GeneratedBy")}: {document.GeneratedBy} | {generatedAtLabel}",
                isRtl, bold: false, colorHex: "64748B", fontSizeHalfPt: "18"));

            // KPIs Table
            if (document.Kpis.Count > 0)
            {
                body.AppendChild(CreateParagraph(localizer.Get("SummarySheet"), isRtl, bold: true, colorHex: "0F172A", fontSizeHalfPt: "24"));
                var kpiTable = CreateStyledTable(isRtl);
                foreach (var kpi in document.Kpis)
                {
                    ct.ThrowIfCancellationRequested();
                    var tr = new TableRow();
                    var kpiValueText = loc is not null
                        ? PlatformFormattingService.ApplyNumeralSystem(kpi.Value, loc.NumeralSystem)
                        : kpi.Value;
                    tr.Append(CreateCell(kpi.Label, isRtl, bold: true, fillHex: "F0FDFA"));
                    tr.Append(CreateCell(kpiValueText, isRtl, bold: false));
                    kpiTable.Append(tr);
                }
                body.AppendChild(kpiTable);
            }

            // Embedded PNG Charts
            if (document.IncludeCharts && document.Charts.Count > 0)
            {
                body.AppendChild(CreateParagraph(localizer.Get("ChartsSheet"), isRtl, bold: true, colorHex: "0F172A", fontSizeHalfPt: "24"));
                uint imgId = 1;
                foreach (var chart in document.Charts.Take(4))
                {
                    ct.ThrowIfCancellationRequested();
                    var pngBytes = SkiaChartRenderer.RenderChartPng(chart, isRtl);
                    var imagePart = mainPart.AddImagePart(ImagePartType.Png);
                    using (var imgStream = new MemoryStream(pngBytes))
                    {
                        imagePart.FeedData(imgStream);
                    }
                    var relId = mainPart.GetIdOfPart(imagePart);
                    body.AppendChild(CreateImageParagraph(relId, imgId++, chart.Title, 5400000L, 2130000L));
                }
            }

            // Detailed Data Table
            if (document.Columns.Count > 0)
            {
                body.AppendChild(CreateParagraph(localizer.Get("DetailsSheet"), isRtl, bold: true, colorHex: "0F172A", fontSizeHalfPt: "24"));
                var table = CreateStyledTable(isRtl);

                var headerRow = new TableRow();
                foreach (var col in document.Columns)
                {
                    headerRow.Append(CreateCell(col.Label, isRtl, bold: true, fillHex: "0D9488", textColorHex: "FFFFFF"));
                }
                table.Append(headerRow);

                foreach (var row in document.Rows)
                {
                    ct.ThrowIfCancellationRequested();
                    var tr = new TableRow();
                    foreach (var col in document.Columns)
                    {
                        row.TryGetValue(col.Key, out var val);
                        var text = val switch
                        {
                            null => "—",
                            DateTime dt => loc is not null
                                ? PlatformFormattingService.FormatDateTime(dt, loc, lang)
                                : dt.ToString("yyyy-MM-dd HH:mm"),
                            DateOnly d => loc is not null
                                ? PlatformFormattingService.FormatDate(d.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc), loc, lang)
                                : d.ToString("yyyy-MM-dd"),
                            decimal dec => loc is not null
                                ? PlatformFormattingService.FormatNumber(dec, loc, lang, 2)
                                : dec.ToString("N2"),
                            int i => loc is not null
                                ? PlatformFormattingService.FormatNumber(i, loc, lang, 0)
                                : i.ToString("N0"),
                            long l => loc is not null
                                ? PlatformFormattingService.FormatNumber(l, loc, lang, 0)
                                : l.ToString("N0"),
                            _ => val.ToString() ?? "—"
                        };
                        tr.Append(CreateCell(text, isRtl, bold: false));
                    }
                    table.Append(tr);
                }

                body.AppendChild(table);
            }

            var secProps = new SectionProperties(
                new HeaderReference { Type = HeaderFooterValues.Default, Id = mainPart.GetIdOfPart(headerPart) },
                new FooterReference { Type = HeaderFooterValues.Default, Id = mainPart.GetIdOfPart(footerPart) },
                new PageSize { Width = 16838U, Height = 11906U, Orient = PageOrientationValues.Landscape },
                new PageMargin { Top = 720, Right = 720U, Bottom = 720, Left = 720U });
            if (isRtl) secProps.Append(new BiDi());
            body.AppendChild(secProps);

            mainPart.Document.Save();
        }

        return ms.ToArray();
    }

    private static Paragraph CreateParagraph(string text, bool isRtl, bool bold, string colorHex, string fontSizeHalfPt)
    {
        var pPr = new ParagraphProperties(new SpacingBetweenLines { After = "100" });
        if (isRtl) pPr.Append(new BiDi());

        var rPr = new RunProperties(
            new RunFonts { Ascii = "Segoe UI", HighAnsi = "Segoe UI", ComplexScript = "Tahoma" },
            new Color { Val = colorHex },
            new FontSize { Val = fontSizeHalfPt },
            new FontSizeComplexScript { Val = fontSizeHalfPt });
        if (bold)
        {
            rPr.Append(new Bold());
            rPr.Append(new BoldComplexScript());
        }
        if (isRtl) rPr.Append(new RightToLeftText());

        return new Paragraph(pPr, new Run(rPr, new Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    }

    private static Table CreateStyledTable(bool isRtl)
    {
        var tblProps = new TableProperties(
            new TableWidth { Width = "5000", Type = TableWidthUnitValues.Pct },
            new TableBorders(
                new TopBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new BottomBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new LeftBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new RightBorder { Val = BorderValues.Single, Size = 4, Color = "CBD5E1" },
                new InsideHorizontalBorder { Val = BorderValues.Single, Size = 4, Color = "E2E8F0" },
                new InsideVerticalBorder { Val = BorderValues.Single, Size = 4, Color = "E2E8F0" }));
        if (isRtl) tblProps.Append(new BiDiVisual());
        return new Table(tblProps);
    }

    private static TableCell CreateCell(string text, bool isRtl, bool bold, string? fillHex = null, string textColorHex = "0F172A")
    {
        var tcPr = new TableCellProperties(
            new TableCellMargin(
                new TopMargin { Width = "80", Type = TableWidthUnitValues.Dxa },
                new BottomMargin { Width = "80", Type = TableWidthUnitValues.Dxa },
                new LeftMargin { Width = "100", Type = TableWidthUnitValues.Dxa },
                new RightMargin { Width = "100", Type = TableWidthUnitValues.Dxa }));
        if (!string.IsNullOrEmpty(fillHex))
        {
            tcPr.Append(new Shading { Val = ShadingPatternValues.Clear, Color = "auto", Fill = fillHex });
        }
        return new TableCell(tcPr, CreateParagraph(text, isRtl, bold, textColorHex, "18"));
    }

    private static Footer CreatePageNumberFooter(string brand, bool isRtl)
    {
        var pPr = new ParagraphProperties();
        if (isRtl) pPr.Append(new BiDi());
        var p = new Paragraph(pPr,
            new Run(new Text($"{brand}  —  ") { Space = SpaceProcessingModeValues.Preserve }),
            new Run(new FieldChar { FieldCharType = FieldCharValues.Begin }),
            new Run(new FieldCode(" PAGE ")),
            new Run(new FieldChar { FieldCharType = FieldCharValues.Separate }),
            new Run(new Text("1")),
            new Run(new FieldChar { FieldCharType = FieldCharValues.End }),
            new Run(new Text(" / ") { Space = SpaceProcessingModeValues.Preserve }),
            new Run(new FieldChar { FieldCharType = FieldCharValues.Begin }),
            new Run(new FieldCode(" NUMPAGES ")),
            new Run(new FieldChar { FieldCharType = FieldCharValues.Separate }),
            new Run(new Text("1")),
            new Run(new FieldChar { FieldCharType = FieldCharValues.End }));
        return new Footer(p);
    }

    private static Paragraph CreateImageParagraph(string relationshipId, uint docPrId, string name, long cx, long cy)
    {
        var element = new Drawing(
            new DW.Inline(
                new DW.Extent { Cx = cx, Cy = cy },
                new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                new DW.DocProperties { Id = docPrId, Name = name },
                new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = docPrId, Name = $"{name}.png" },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relationshipId },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                new A.Transform2D(
                                    new A.Offset { X = 0L, Y = 0L },
                                    new A.Extents { Cx = cx, Cy = cy }),
                                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle }))
                    )
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" })
            )
            { DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U });

        return new Paragraph(new Run(element));
    }
}
