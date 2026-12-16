using System.Globalization;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Settings.Localization;
using Taboor_Application.Features.Settings.Services;
using Taboor_Domain.Entities.Billing;
using Taboor_Infrastructure.Services.Exports;

namespace Taboor_Infrastructure.Services.Billing;

/// <summary>
/// Branded EN/AR (LTR/RTL) PDF generator for Invoices, Receipts, and Credit Notes.
/// Reuses SkiaSharp + SkiaSharp.HarfBuzz (SkiaChartRenderer.DrawShapedText) and renders exclusively
/// from immutable historical document snapshots.
/// </summary>
public sealed class BillingDocumentPdfGenerator(
    IPlatformSettingsService? platformSettingsService = null) : IBillingDocumentPdfGenerator
{
    private static readonly SKColor InkColor = SKColor.Parse("#0b4c56");
    private static readonly SKColor DeepTealColor = SKColor.Parse("#103f4b");
    private static readonly SKColor TealColor = SKColor.Parse("#159f99");
    private static readonly SKColor SoftTealColor = SKColor.Parse("#e3f3ee");
    private static readonly SKColor AmberColor = SKColor.Parse("#f6a253");
    private static readonly SKColor CreamColor = SKColor.Parse("#f5f0e7");
    private static readonly SKColor PaperColor = SKColor.Parse("#fffdf8");
    private static readonly SKColor MutedColor = SKColor.Parse("#475569");
    private static readonly SKColor BorderColor = SKColor.Parse("#CBD5E1");

    private const float PageW = 595f; // A4 Portrait
    private const float PageH = 842f;
    private const float Margin = 36f;

    public async Task<GeneratedBillingPdf> GenerateInvoicePdfAsync(
        BillingInvoice invoice,
        BillingPdfLanguage language,
        CancellationToken ct = default)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;

        var isRtl = language == BillingPdfLanguage.Arabic;
        var lang = isRtl ? "ar" : "en";
        var docTitle = invoice.Status switch
        {
            InvoiceStatus.Draft => isRtl ? "مسودة فاتورة (غير رسمية)" : "DRAFT INVOICE (UNISSUED)",
            InvoiceStatus.Void => isRtl ? "فاتورة ملغاة" : "VOID INVOICE",
            _ => isRtl ? "فاتورة" : "INVOICE"
        };
        var brandName = ResolveBrandName(invoice.IssuerNameEnSnapshot, invoice.IssuerNameArSnapshot, isRtl);

        using var ms = new MemoryStream();
        using var pdf = SKDocument.CreatePdf(ms);

        int pageNum = 1;
        var canvas = StartPage(pdf, docTitle, invoice.InvoiceNumber, invoice.Environment, brandName, isRtl);
        float y = Margin + 94f;

        // Metadata & Party snapshots
        var issueDateStr = invoice.IssuedAtUtc.HasValue
            ? FormatDate(invoice.IssuedAtUtc.Value, loc, lang)
            : (isRtl ? "مسودة" : "Draft");
        var dueDateStr = invoice.DueAtUtc.HasValue
            ? FormatDate(invoice.DueAtUtc.Value, loc, lang)
            : (isRtl ? "لا يوجد تاريخ استحقاق" : "No Due Date");

        y = DrawKeyValuePairRow(canvas, y, isRtl,
            (isRtl ? "الحالة" : "Status", LocalizeInvoiceStatus(invoice.Status, invoice.WorkflowType, invoice.Total, isRtl)),
            (isRtl ? "تاريخ الإصدار" : "Issue Date", issueDateStr),
            (isRtl ? "تاريخ الاستحقاق" : "Due Date", dueDateStr));

        y = DrawPartyCards(
            canvas, y, isRtl,
            issuerTitle: isRtl ? "المُصدر" : "From",
            issuerName: brandName,
            issuerDetails: BuildIssuerLines(
                invoice.IssuerAddressEnSnapshot,
                invoice.IssuerAddressArSnapshot,
                invoice.IssuerCommercialRegSnapshot,
                invoice.IssuerTaxRegSnapshot,
                invoice.IssuerEmailSnapshot,
                isRtl),
            recipientTitle: isRtl ? "إلى" : "Bill To",
            recipientName: invoice.TenantNameSnapshot,
            recipientDetails: BuildTenantLines(invoice.TenantEmailSnapshot, invoice.TenantPhoneSnapshot, invoice.TenantAddressSnapshot));

        // Line items table (multi-page capable with repeated header)
        var sortedLines = invoice.LineItems.OrderBy(x => x.SortOrder).ToList();
        y = DrawInvoiceTableHeader(canvas, y, isRtl);

        foreach (var line in sortedLines)
        {
            ct.ThrowIfCancellationRequested();
            var desc = isRtl ? line.DescriptionAr : line.DescriptionEn;
            var wrapped = WrapText(desc, 42);
            var rowH = Math.Max(24f, wrapped.Count * 13f + 10f);

            if (y + rowH > PageH - Margin - 130f)
            {
                DrawFooter(canvas, pageNum, brandName, isRtl);
                pdf.EndPage();
                pageNum++;
                canvas = StartPage(pdf, docTitle, invoice.InvoiceNumber, invoice.Environment, brandName, isRtl);
                y = Margin + 94f;
                y = DrawInvoiceTableHeader(canvas, y, isRtl);
            }

            DrawInvoiceTableRow(canvas, y, rowH, wrapped, line, invoice.Currency, loc, lang, isRtl);
            y += rowH;
        }

        var isZeroOrComplimentary = invoice.Status != InvoiceStatus.Void &&
                                    (invoice.WorkflowType == BillingWorkflowType.Complimentary || invoice.Total == 0m);
        var totalsRequiredH = isZeroOrComplimentary ? 230f : 150f;

        // Totals block (ensure enough room on page)
        if (y + totalsRequiredH > PageH - Margin - 28f)
        {
            DrawFooter(canvas, pageNum, brandName, isRtl);
            pdf.EndPage();
            pageNum++;
            canvas = StartPage(pdf, docTitle, invoice.InvoiceNumber, invoice.Environment, brandName, isRtl);
            y = Margin + 94f;
        }

        y += 12f;
        y = DrawTotalsBox(canvas, y, invoice, loc, lang, isRtl);

        if (isZeroOrComplimentary)
        {
            y += 12f;
            y = DrawComplimentaryNoticeBox(canvas, y, invoice, loc, lang, isRtl);
        }

        if (!string.IsNullOrWhiteSpace(invoice.Notes))
        {
            y += 12f;
            var notesHeader = isRtl ? "ملاحظات:" : "Notes:";
            var anchorX = isRtl ? PageW - Margin : Margin;
            SkiaChartRenderer.DrawShapedText(canvas, notesHeader, anchorX, y, 9f, DeepTealColor, isBold: true, rightAlign: isRtl);
            y += 14f;
            foreach (var nLine in WrapText(invoice.Notes, 85))
            {
                SkiaChartRenderer.DrawShapedText(canvas, nLine, anchorX, y, 8.5f, MutedColor, rightAlign: isRtl, maxWidth: PageW - Margin * 2);
                y += 12f;
            }
        }

        DrawFooter(canvas, pageNum, brandName, isRtl);
        pdf.EndPage();
        pdf.Close();

        return new GeneratedBillingPdf(
            ms.ToArray(),
            $"{invoice.InvoiceNumber}-{lang}.pdf");
    }

    public async Task<GeneratedBillingPdf> GenerateReceiptPdfAsync(
        BillingReceipt receipt,
        BillingInvoice invoice,
        BillingPdfLanguage language,
        CancellationToken ct = default)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;

        var isRtl = language == BillingPdfLanguage.Arabic;
        var lang = isRtl ? "ar" : "en";
        var docTitle = isRtl ? "إيصال سداد" : "PAYMENT RECEIPT";
        var brandName = ResolveBrandName(receipt.IssuerNameEnSnapshot, receipt.IssuerNameArSnapshot, isRtl);

        using var ms = new MemoryStream();
        using var pdf = SKDocument.CreatePdf(ms);

        var canvas = StartPage(pdf, docTitle, receipt.ReceiptNumber, receipt.Environment, brandName, isRtl);
        float y = Margin + 94f;

        y = DrawKeyValuePairRow(canvas, y, isRtl,
            (isRtl ? "رقم الفاتورة" : "Invoice Ref", invoice.InvoiceNumber),
            (isRtl ? "تاريخ السداد" : "Payment Date", FormatDate(receipt.PaymentDateUtc, loc, lang)),
            (isRtl ? "طريقة الدفع" : "Method", LocalizePaymentMethod(receipt.PaymentMethodSnapshot, isRtl)));

        y = DrawPartyCards(
            canvas, y, isRtl,
            issuerTitle: isRtl ? "المُصدر" : "Issued By",
            issuerName: brandName,
            issuerDetails: BuildIssuerLines(
                receipt.IssuerAddressEnSnapshot,
                receipt.IssuerAddressArSnapshot,
                receipt.IssuerCommercialRegSnapshot,
                receipt.IssuerTaxRegSnapshot,
                receipt.IssuerEmailSnapshot,
                isRtl),
            recipientTitle: isRtl ? "المُستلم منه" : "Received From",
            recipientName: receipt.TenantNameSnapshot ?? invoice.TenantNameSnapshot,
            recipientDetails: string.IsNullOrWhiteSpace(receipt.PaymentReferenceSnapshot)
                ? []
                : [isRtl ? $"مرجع الدفع: {receipt.PaymentReferenceSnapshot}" : $"Payment Ref: {receipt.PaymentReferenceSnapshot}"]);

        using var boxBg = new SKPaint { Color = SoftTealColor, Style = SKPaintStyle.Fill };
        using var boxBorder = new SKPaint { Color = TealColor, Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
        var boxRect = new SKRect(Margin, y + 6f, PageW - Margin, y + 66f);
        canvas.DrawRoundRect(boxRect, 6, 6, boxBg);
        canvas.DrawRoundRect(boxRect, 6, 6, boxBorder);

        var anchorX = isRtl ? boxRect.Right - 14f : boxRect.Left + 14f;
        SkiaChartRenderer.DrawShapedText(
            canvas,
            isRtl ? "المبلغ المحصل المؤكد" : "Confirmed Collected Amount",
            anchorX,
            boxRect.Top + 22f,
            10f,
            DeepTealColor,
            isBold: true,
            rightAlign: isRtl);

        DrawMoneyText(
            canvas,
            receipt.Amount,
            receipt.Currency,
            loc,
            lang,
            anchorX,
            boxRect.Top + 46f,
            16f,
            InkColor,
            isBold: true,
            rightAlign: isRtl);

        DrawFooter(canvas, 1, brandName, isRtl);
        pdf.EndPage();
        pdf.Close();

        return new GeneratedBillingPdf(ms.ToArray(), $"{receipt.ReceiptNumber}-{lang}.pdf");
    }

    public async Task<GeneratedBillingPdf> GenerateCreditNotePdfAsync(
        BillingCreditNote creditNote,
        BillingInvoice invoice,
        BillingPdfLanguage language,
        CancellationToken ct = default)
    {
        var loc = platformSettingsService is not null
            ? await platformSettingsService.GetLocalizationSettingsAsync(ct)
            : null;

        var isRtl = language == BillingPdfLanguage.Arabic;
        var lang = isRtl ? "ar" : "en";
        var docTitle = isRtl ? "إشعار دائن" : "CREDIT NOTE";
        var brandName = ResolveBrandName(creditNote.IssuerNameEnSnapshot, creditNote.IssuerNameArSnapshot, isRtl);

        using var ms = new MemoryStream();
        using var pdf = SKDocument.CreatePdf(ms);

        var canvas = StartPage(pdf, docTitle, creditNote.CreditNoteNumber, creditNote.Environment, brandName, isRtl);
        float y = Margin + 94f;

        y = DrawKeyValuePairRow(canvas, y, isRtl,
            (isRtl ? "الفاتورة الأصلية" : "Original Invoice", creditNote.OriginalInvoiceNumberSnapshot ?? invoice.InvoiceNumber),
            (isRtl ? "تاريخ الإصدار" : "Issue Date", FormatDate(creditNote.IssuedAtUtc, loc, lang)),
            (isRtl ? "العملة" : "Currency", creditNote.Currency));

        y = DrawPartyCards(
            canvas, y, isRtl,
            issuerTitle: isRtl ? "المُصدر" : "Issued By",
            issuerName: brandName,
            issuerDetails: BuildIssuerLines(
                creditNote.IssuerAddressEnSnapshot,
                creditNote.IssuerAddressArSnapshot,
                creditNote.IssuerCommercialRegSnapshot,
                creditNote.IssuerTaxRegSnapshot,
                null,
                isRtl),
            recipientTitle: isRtl ? "إلى" : "Credited To",
            recipientName: creditNote.TenantNameSnapshot ?? invoice.TenantNameSnapshot,
            recipientDetails: creditNote.RefundId.HasValue
                ? [$"{(isRtl ? "مرجع الاسترداد:" : "Refund ID:")} {creditNote.RefundId.Value:D}"]
                : []);

        using var boxBg = new SKPaint { Color = SoftTealColor, Style = SKPaintStyle.Fill };
        using var boxBorder = new SKPaint { Color = TealColor, Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
        var boxRect = new SKRect(Margin, y + 6f, PageW - Margin, y + 66f);
        canvas.DrawRoundRect(boxRect, 6, 6, boxBg);
        canvas.DrawRoundRect(boxRect, 6, 6, boxBorder);

        var anchorX = isRtl ? boxRect.Right - 14f : boxRect.Left + 14f;
        SkiaChartRenderer.DrawShapedText(
            canvas,
            isRtl ? "قيمة الإشعار الدائن" : "Credit Amount",
            anchorX,
            boxRect.Top + 22f,
            10f,
            DeepTealColor,
            isBold: true,
            rightAlign: isRtl);

        DrawMoneyText(
            canvas,
            creditNote.Amount,
            creditNote.Currency,
            loc,
            lang,
            anchorX,
            boxRect.Top + 46f,
            16f,
            InkColor,
            isBold: true,
            rightAlign: isRtl);

        y = boxRect.Bottom + 18f;
        var reasonLabel = isRtl ? "السبب:" : "Reason:";
        var rx = isRtl ? PageW - Margin : Margin;
        SkiaChartRenderer.DrawShapedText(canvas, reasonLabel, rx, y, 9.5f, DeepTealColor, isBold: true, rightAlign: isRtl);
        y += 14f;
        foreach (var rLine in WrapText(creditNote.Reason, 85))
        {
            SkiaChartRenderer.DrawShapedText(canvas, rLine, rx, y, 9f, MutedColor, rightAlign: isRtl, maxWidth: PageW - Margin * 2);
            y += 13f;
        }

        DrawFooter(canvas, 1, brandName, isRtl);
        pdf.EndPage();
        pdf.Close();

        return new GeneratedBillingPdf(ms.ToArray(), $"{creditNote.CreditNoteNumber}-{lang}.pdf");
    }

    private static SKCanvas StartPage(
        SKDocument pdf,
        string docTitle,
        string docNumber,
        BillingEnvironment environment,
        string brandName,
        bool isRtl)
    {
        var canvas = pdf.BeginPage(PageW, PageH);

        // Paper background
        using var paperPaint = new SKPaint { Color = PaperColor, Style = SKPaintStyle.Fill };
        canvas.DrawRect(0, 0, PageW, PageH, paperPaint);

        // Top Deep Teal / Teal brand strip
        using var topBar = new SKPaint { Color = InkColor, Style = SKPaintStyle.Fill };
        canvas.DrawRect(0, 0, PageW, 8f, topBar);

        if (environment == BillingEnvironment.Test)
        {
            using var testBanner = new SKPaint { Color = AmberColor, Style = SKPaintStyle.Fill };
            canvas.DrawRect(Margin, 18f, PageW - Margin * 2, 18f, testBanner);
            var bannerText = isRtl
                ? "مستند اختباري (وضع الاختبار) — غير صالح للاستخدام الضريبي أو المحاسبي الفعلي"
                : "TEST DOCUMENT (TEST MODE) — NOT FOR PRODUCTION ACCOUNTING OR TAX USE";
            SkiaChartRenderer.DrawShapedText(
                canvas, bannerText,
                isRtl ? PageW - Margin - 8f : Margin + 8f, 30.5f,
                8f, DeepTealColor, isBold: true, rightAlign: isRtl, maxWidth: PageW - Margin * 2 - 16f);
        }

        float titleY = environment == BillingEnvironment.Test ? 58f : 42f;
        const float logoBox = 24f;
        const float logoOffset = 4f;
        const float logoTotal = logoBox + logoOffset;
        var logoX = isRtl ? PageW - Margin - logoTotal : Margin;
        var logoY = titleY - 19f;
        DrawTaboorLogo(canvas, logoX, logoY, logoBox, logoOffset);

        var brandX = isRtl ? logoX - 8f : logoX + logoTotal + 8f;
        var oppositeX = isRtl ? Margin : PageW - Margin;

        SkiaChartRenderer.DrawShapedText(canvas, brandName, brandX, titleY, 16f, InkColor, isBold: true, rightAlign: isRtl);
        SkiaChartRenderer.DrawShapedText(canvas, docTitle, oppositeX, titleY, 15f, TealColor, isBold: true, rightAlign: !isRtl);
        SkiaChartRenderer.DrawShapedText(canvas, docNumber, oppositeX, titleY + 18f, 10f, DeepTealColor, isBold: true, rightAlign: !isRtl);

        using var div = new SKPaint { Color = BorderColor, StrokeWidth = 1f };
        canvas.DrawLine(Margin, Margin + 76f, PageW - Margin, Margin + 76f, div);
        return canvas;
    }

    private static float DrawKeyValuePairRow(
        SKCanvas canvas,
        float y,
        bool isRtl,
        params (string Label, string Value)[] items)
    {
        var contentW = PageW - Margin * 2;
        var colW = contentW / items.Length;

        using var bg = new SKPaint { Color = CreamColor, Style = SKPaintStyle.Fill };
        canvas.DrawRoundRect(new SKRect(Margin, y, PageW - Margin, y + 36f), 4, 4, bg);

        for (var i = 0; i < items.Length; i++)
        {
            var x = isRtl
                ? PageW - Margin - i * colW - 10f
                : Margin + i * colW + 10f;

            SkiaChartRenderer.DrawShapedText(canvas, items[i].Label, x, y + 13f, 7.5f, MutedColor, rightAlign: isRtl, maxWidth: colW - 16f);
            SkiaChartRenderer.DrawShapedText(canvas, items[i].Value, x, y + 28f, 9f, DeepTealColor, isBold: true, rightAlign: isRtl, maxWidth: colW - 16f);
        }

        return y + 46f;
    }

    private static float DrawPartyCards(
        SKCanvas canvas,
        float y,
        bool isRtl,
        string issuerTitle,
        string issuerName,
        IReadOnlyList<string> issuerDetails,
        string recipientTitle,
        string recipientName,
        IReadOnlyList<string> recipientDetails)
    {
        var contentW = PageW - Margin * 2;
        var cardW = (contentW - 12f) / 2f;
        var maxLines = Math.Max(issuerDetails.Count, recipientDetails.Count);
        var cardH = Math.Max(58f, 36f + maxLines * 12f + 8f);

        var issuerRect = isRtl
            ? new SKRect(PageW - Margin - cardW, y, PageW - Margin, y + cardH)
            : new SKRect(Margin, y, Margin + cardW, y + cardH);
        var recipientRect = isRtl
            ? new SKRect(Margin, y, Margin + cardW, y + cardH)
            : new SKRect(PageW - Margin - cardW, y, PageW - Margin, y + cardH);

        using var border = new SKPaint { Color = BorderColor, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f };
        canvas.DrawRoundRect(issuerRect, 4, 4, border);
        canvas.DrawRoundRect(recipientRect, 4, 4, border);

        DrawCardContent(canvas, issuerRect, issuerTitle, issuerName, issuerDetails, isRtl);
        DrawCardContent(canvas, recipientRect, recipientTitle, recipientName, recipientDetails, isRtl);

        return y + cardH + 14f;
    }

    private static void DrawCardContent(
        SKCanvas canvas,
        SKRect rect,
        string title,
        string name,
        IReadOnlyList<string> details,
        bool isRtl)
    {
        var x = isRtl ? rect.Right - 10f : rect.Left + 10f;
        var w = rect.Width - 20f;
        SkiaChartRenderer.DrawShapedText(canvas, title, x, rect.Top + 14f, 7.5f, TealColor, isBold: true, rightAlign: isRtl, maxWidth: w);
        SkiaChartRenderer.DrawShapedText(canvas, name, x, rect.Top + 28f, 9.5f, InkColor, isBold: true, rightAlign: isRtl, maxWidth: w);
        float ly = rect.Top + 42f;
        foreach (var d in details)
        {
            SkiaChartRenderer.DrawShapedText(canvas, d, x, ly, 8f, MutedColor, rightAlign: isRtl, maxWidth: w);
            ly += 12f;
        }
    }

    private static float DrawInvoiceTableHeader(SKCanvas canvas, float y, bool isRtl)
    {
        const float h = 24f;
        using var hdrBg = new SKPaint { Color = InkColor, Style = SKPaintStyle.Fill };
        canvas.DrawRect(Margin, y, PageW - Margin * 2, h, hdrBg);

        var cols = isRtl
            ? new[] { ("البند", 230f), ("الكمية", 50f), ("السعر", 80f), ("الخصم", 75f), ("الإجمالي", 88f) }
            : new[] { ("Description", 230f), ("Qty", 50f), ("Unit Price", 80f), ("Discount", 75f), ("Total", 88f) };

        float cursor = isRtl ? PageW - Margin : Margin;
        foreach (var (label, width) in cols)
        {
            var tx = isRtl ? cursor - 6f : cursor + 6f;
            SkiaChartRenderer.DrawShapedText(canvas, label, tx, y + 16f, 8.5f, SKColors.White, isBold: true, rightAlign: isRtl, maxWidth: width - 10f);
            cursor = isRtl ? cursor - width : cursor + width;
        }

        return y + h;
    }

    private static void DrawInvoiceTableRow(
        SKCanvas canvas,
        float y,
        float rowH,
        IReadOnlyList<string> wrappedDesc,
        BillingInvoiceLineItem line,
        string currency,
        LocalizationPlatformSettings? loc,
        string lang,
        bool isRtl)
    {
        using var linePaint = new SKPaint { Color = BorderColor, StrokeWidth = 0.6f };
        canvas.DrawLine(Margin, y + rowH, PageW - Margin, y + rowH, linePaint);

        var widths = new[] { 230f, 50f, 80f, 75f, 88f };
        float cursor = isRtl ? PageW - Margin : Margin;

        // Description (wrapped)
        var descX = isRtl ? cursor - 6f : cursor + 6f;
        float dy = y + 14f;
        foreach (var dLine in wrappedDesc)
        {
            SkiaChartRenderer.DrawShapedText(canvas, dLine, descX, dy, 8.5f, DeepTealColor, rightAlign: isRtl, maxWidth: widths[0] - 12f);
            dy += 13f;
        }
        cursor = isRtl ? cursor - widths[0] : cursor + widths[0];

        // Quantity (centered/aligned numeric)
        var qtyX = isRtl ? cursor - 6f : cursor + 6f;
        SkiaChartRenderer.DrawShapedText(
            canvas,
            line.Quantity.ToString(CultureInfo.InvariantCulture),
            qtyX,
            y + 14f,
            8.5f,
            DeepTealColor,
            isBold: false,
            rightAlign: isRtl,
            maxWidth: widths[1] - 10f);
        cursor = isRtl ? cursor - widths[1] : cursor + widths[1];

        var moneyValues = new[]
        {
            (line.UnitPrice, false),
            (line.DiscountAmount, false),
            (line.LineTotal, true)
        };

        for (var i = 0; i < moneyValues.Length; i++)
        {
            var colWidth = widths[i + 2];
            var tx = isRtl ? cursor - 6f : cursor + 6f;
            DrawMoneyText(
                canvas,
                moneyValues[i].Item1,
                currency,
                loc,
                lang,
                tx,
                y + 14f,
                8.5f,
                DeepTealColor,
                isBold: moneyValues[i].Item2,
                rightAlign: isRtl,
                maxWidth: colWidth - 10f);
            cursor = isRtl ? cursor - colWidth : cursor + colWidth;
        }
    }

    private static float DrawTotalsBox(
        SKCanvas canvas,
        float y,
        BillingInvoice invoice,
        LocalizationPlatformSettings? loc,
        string lang,
        bool isRtl)
    {
        const float boxW = 240f;
        var rect = isRtl
            ? new SKRect(Margin, y, Margin + boxW, y + 116f)
            : new SKRect(PageW - Margin - boxW, y, PageW - Margin, y + 116f);

        using var bg = new SKPaint { Color = CreamColor, Style = SKPaintStyle.Fill };
        using var border = new SKPaint { Color = BorderColor, Style = SKPaintStyle.Stroke, StrokeWidth = 0.8f };
        canvas.DrawRoundRect(rect, 4, 4, bg);
        canvas.DrawRoundRect(rect, 4, 4, border);

        var rows = new List<(string Label, decimal Amount, bool Bold)>
        {
            (isRtl ? "المجموع الفرعي" : "Subtotal", invoice.Subtotal, false),
            (isRtl ? "الخصم" : "Discount", invoice.DiscountTotal, false),
            (invoice.TaxRateSnapshot > 0m
                ? (isRtl ? $"الضريبة المتضمنة ({invoice.TaxRateSnapshot:0.##}%)" : $"Included Tax ({invoice.TaxRateSnapshot:0.##}%)")
                : (isRtl ? "الضريبة" : "Tax"),
             invoice.TaxTotal, false),
            (isRtl ? "الإجمالي النهائي" : "Total", invoice.Total, true),
            (isRtl ? "المبلغ المحصل" : "Amount Paid", invoice.AmountPaid, false),
            (isRtl ? "المبلغ المستحق" : "Balance Due", invoice.OutstandingBalance, true)
        };

        float ry = rect.Top + 16f;
        foreach (var (label, amount, bold) in rows)
        {
            var labelX = isRtl ? rect.Right - 10f : rect.Left + 10f;
            var valX = isRtl ? rect.Left + 10f : rect.Right - 10f;
            SkiaChartRenderer.DrawShapedText(canvas, label, labelX, ry, 8.5f, bold ? InkColor : MutedColor, isBold: bold, rightAlign: isRtl, maxWidth: 115f);
            DrawMoneyText(canvas, amount, invoice.Currency, loc, lang, valX, ry, 8.5f, bold ? InkColor : DeepTealColor, isBold: bold, rightAlign: !isRtl, maxWidth: 110f);
            ry += 17f;
        }

        return rect.Bottom;
    }

    private static float DrawComplimentaryNoticeBox(
        SKCanvas canvas,
        float y,
        BillingInvoice invoice,
        LocalizationPlatformSettings? loc,
        string lang,
        bool isRtl)
    {
        var isComplimentary = invoice.WorkflowType == BillingWorkflowType.Complimentary;
        var title = isComplimentary
            ? (isRtl ? "اشتراك مجاني — لا يتطلب الدفع" : "COMPLIMENTARY — No payment required")
            : (isRtl ? "باقة مجانية — لا يتطلب الدفع" : "FREE PLAN — No payment required");

        using var bg = new SKPaint { Color = SoftTealColor, Style = SKPaintStyle.Fill };
        using var border = new SKPaint { Color = TealColor, Style = SKPaintStyle.Stroke, StrokeWidth = 0.9f };
        var boxRect = new SKRect(Margin, y, PageW - Margin, y + 54f);
        canvas.DrawRoundRect(boxRect, 4, 4, bg);
        canvas.DrawRoundRect(boxRect, 4, 4, border);

        var anchorX = isRtl ? boxRect.Right - 12f : boxRect.Left + 12f;
        SkiaChartRenderer.DrawShapedText(canvas, title, anchorX, boxRect.Top + 18f, 9.5f, InkColor, isBold: true, rightAlign: isRtl, maxWidth: boxRect.Width - 24f);

        var collectedLabel = isRtl ? "المبلغ المحصل:" : "Amount collected:";
        var balanceLabel = isRtl ? "المبلغ المستحق:" : "Outstanding balance:";

        if (isRtl)
        {
            SkiaChartRenderer.DrawShapedText(canvas, collectedLabel, anchorX, boxRect.Top + 38f, 8.5f, DeepTealColor, rightAlign: true);
            DrawMoneyText(canvas, 0m, invoice.Currency, loc, lang, anchorX - 74f, boxRect.Top + 38f, 8.5f, InkColor, isBold: true, rightAlign: true);
            var secondAnchor = boxRect.Left + 190f;
            SkiaChartRenderer.DrawShapedText(canvas, balanceLabel, secondAnchor, boxRect.Top + 38f, 8.5f, DeepTealColor, rightAlign: true);
            DrawMoneyText(canvas, invoice.OutstandingBalance, invoice.Currency, loc, lang, secondAnchor - 78f, boxRect.Top + 38f, 8.5f, InkColor, isBold: true, rightAlign: true);
        }
        else
        {
            SkiaChartRenderer.DrawShapedText(canvas, collectedLabel, anchorX, boxRect.Top + 38f, 8.5f, DeepTealColor, rightAlign: false);
            DrawMoneyText(canvas, 0m, invoice.Currency, loc, lang, anchorX + 82f, boxRect.Top + 38f, 8.5f, InkColor, isBold: true, rightAlign: false);
            var secondAnchor = boxRect.Left + 260f;
            SkiaChartRenderer.DrawShapedText(canvas, balanceLabel, secondAnchor, boxRect.Top + 38f, 8.5f, DeepTealColor, rightAlign: false);
            DrawMoneyText(canvas, invoice.OutstandingBalance, invoice.Currency, loc, lang, secondAnchor + 98f, boxRect.Top + 38f, 8.5f, InkColor, isBold: true, rightAlign: false);
        }

        return boxRect.Bottom;
    }

    private static void DrawFooter(SKCanvas canvas, int pageNum, string brandName, bool isRtl)
    {
        var y = PageH - Margin + 12f;
        var pageText = isRtl ? $"صفحة {pageNum}" : $"Page {pageNum}";
        if (isRtl)
        {
            SkiaChartRenderer.DrawShapedText(canvas, brandName, PageW - Margin, y, 8f, MutedColor, rightAlign: true);
            SkiaChartRenderer.DrawShapedText(canvas, pageText, Margin, y, 8f, MutedColor, rightAlign: false);
        }
        else
        {
            SkiaChartRenderer.DrawShapedText(canvas, brandName, Margin, y, 8f, MutedColor, rightAlign: false);
            SkiaChartRenderer.DrawShapedText(canvas, pageText, PageW - Margin, y, 8f, MutedColor, rightAlign: true);
        }
    }

    private static string ResolveBrandName(string? en, string? ar, bool isRtl)
        => isRtl
            ? (!string.IsNullOrWhiteSpace(ar) ? ar : "طابور")
            : (!string.IsNullOrWhiteSpace(en) ? en : "Taboor");

    private static IReadOnlyList<string> BuildIssuerLines(
        string? addrEn,
        string? addrAr,
        string? cr,
        string? taxReg,
        string? email,
        bool isRtl)
    {
        var list = new List<string>();
        var addr = isRtl ? (addrAr ?? addrEn) : (addrEn ?? addrAr);
        if (!string.IsNullOrWhiteSpace(addr)) list.Add(addr);
        if (!string.IsNullOrWhiteSpace(cr)) list.Add($"{(isRtl ? "س.ت:" : "CR:")} {cr}");
        if (!string.IsNullOrWhiteSpace(taxReg)) list.Add($"{(isRtl ? "ر.ض:" : "Tax ID:")} {taxReg}");
        if (!string.IsNullOrWhiteSpace(email)) list.Add(email);
        return list;
    }

    private static IReadOnlyList<string> BuildTenantLines(string? email, string? phone, string? addr)
    {
        var list = new List<string>();
        if (!string.IsNullOrWhiteSpace(addr)) list.Add(addr);
        if (!string.IsNullOrWhiteSpace(email)) list.Add(email);
        if (!string.IsNullOrWhiteSpace(phone)) list.Add(phone);
        return list;
    }

    private static string LocalizeInvoiceStatus(InvoiceStatus status, BillingWorkflowType workflowType, decimal total, bool isRtl)
    {
        if (status == InvoiceStatus.Paid && workflowType == BillingWorkflowType.Complimentary)
            return isRtl ? "اشتراك مجاني" : "Complimentary";
        if (status == InvoiceStatus.Paid && total == 0m)
            return isRtl ? "باقة مجانية" : "Free Plan";

        return (status, isRtl) switch
        {
            (InvoiceStatus.Draft, true) => "مسودة",
            (InvoiceStatus.Draft, false) => "Draft",
            (InvoiceStatus.Unpaid, true) => "غير مدفوعة",
            (InvoiceStatus.Unpaid, false) => "Unpaid",
            (InvoiceStatus.PartiallyPaid, true) => "مدفوعة جزئياً",
            (InvoiceStatus.PartiallyPaid, false) => "Partially Paid",
            (InvoiceStatus.Paid, true) => "مدفوعة",
            (InvoiceStatus.Paid, false) => "Paid",
            (InvoiceStatus.Overdue, true) => "متأخرة",
            (InvoiceStatus.Overdue, false) => "Overdue",
            (InvoiceStatus.Void, true) => "ملغاة",
            (InvoiceStatus.Void, false) => "Void",
            _ => status.ToString()
        };
    }

    private static string LocalizePaymentMethod(string? method, bool isRtl)
    {
        if (!isRtl || string.IsNullOrWhiteSpace(method))
            return method ?? string.Empty;

        return method.Trim().ToLowerInvariant() switch
        {
            "cash" => "نقدي",
            "banktransfer" or "bank transfer" => "تحويل بنكي",
            "instapay" => "إنستاباي",
            "mobilewallet" or "mobile wallet" => "محفظة إلكترونية",
            "paymob" or "card" => "بطاقة بنكية",
            "other" => "أخرى",
            _ => method
        };
    }

    private static string FormatDate(DateTime utc, LocalizationPlatformSettings? loc, string lang)
        => loc is not null
            ? PlatformFormattingService.FormatDate(utc, loc, lang)
            : utc.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>
    /// Renders monetary values deterministically as [LTR numeric run] + [currency label]
    /// without Unicode control characters or bidi splitting, preventing reversed digits,
    /// detached decimals, or currency overlap across both LTR and RTL layouts.
    /// </summary>
    private static void DrawMoneyText(
        SKCanvas canvas,
        decimal amount,
        string currency,
        LocalizationPlatformSettings? loc,
        string lang,
        float x,
        float y,
        float fontSize,
        SKColor color,
        bool isBold = false,
        bool rightAlign = false,
        float? maxWidth = null)
    {
        var numText = amount.ToString("N2", CultureInfo.InvariantCulture);
        if (loc is not null)
        {
            numText = PlatformFormattingService.ApplyNumeralSystem(numText, loc.NumeralSystem);
        }

        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "EGP" : currency.Trim().ToUpperInvariant();
        var isArabic = string.Equals(lang, "ar", StringComparison.OrdinalIgnoreCase);
        var isArabicCurrency = isArabic && string.Equals(normalizedCurrency, "EGP", StringComparison.OrdinalIgnoreCase);
        var currText = isArabicCurrency ? "ج.م" : normalizedCurrency;

        var tf = isBold
            ? (SKTypeface.FromFamilyName(SkiaChartRenderer.GetTypeface().FamilyName, SKFontStyle.Bold) ?? SkiaChartRenderer.GetTypeface())
            : SkiaChartRenderer.GetTypeface();

        using var shaper = new SKShaper(tf);
        using var font = new SKFont(tf, fontSize);
        using var paint = new SKPaint { Color = color, IsAntialias = true };

        const float gap = 3.5f;
        var numWidth = font.MeasureText(numText);
        var currWidth = MeasureCurrencyWidth(shaper, font, currText, isArabicCurrency);
        var totalWidth = numWidth + gap + currWidth;

        if (maxWidth.HasValue && maxWidth.Value > 10f && totalWidth > maxWidth.Value)
        {
            var scaledSize = Math.Max(6.5f, fontSize * (maxWidth.Value / totalWidth));
            font.Size = scaledSize;
            numWidth = font.MeasureText(numText);
            currWidth = MeasureCurrencyWidth(shaper, font, currText, isArabicCurrency);
            totalWidth = numWidth + gap + currWidth;
        }

        var startX = rightAlign ? x - totalWidth : x;
        var numX = startX;
        var currX = startX + numWidth + gap;

        canvas.DrawText(numText, numX, y, SKTextAlign.Left, font, paint);
        if (isArabicCurrency)
        {
            canvas.DrawShapedText(shaper, currText, currX, y, font, paint);
        }
        else
        {
            canvas.DrawText(currText, currX, y, SKTextAlign.Left, font, paint);
        }
    }

    private static float MeasureCurrencyWidth(SKShaper shaper, SKFont font, string text, bool isArabic)
    {
        if (!isArabic)
            return font.MeasureText(text);

        var shaped = shaper.Shape(text, 0, 0, font);
        return shaped.Width > 0 ? shaped.Width : font.MeasureText(text);
    }

    private static void DrawTaboorLogo(SKCanvas canvas, float x, float y, float boxSize, float offset)
    {
        var cornerRadius = boxSize * 0.26f;

        using var amberPaint = new SKPaint { Color = AmberColor, Style = SKPaintStyle.Fill, IsAntialias = true };
        canvas.DrawRoundRect(new SKRect(x + offset, y + offset, x + offset + boxSize, y + offset + boxSize), cornerRadius, cornerRadius, amberPaint);

        using var inkPaint = new SKPaint { Color = InkColor, Style = SKPaintStyle.Fill, IsAntialias = true };
        canvas.DrawRoundRect(new SKRect(x, y, x + boxSize, y + boxSize), cornerRadius, cornerRadius, inkPaint);

        const string taboorMarkSvgPath =
            "M808 537 L802 525 L785 502 L766 487 L746 477 L726 471 L715 471 " +
            "L711 469 L683 471 L680 473 L667 475 L639 489 L615 511 L600 532 " +
            "L591 541 L584 552 L575 561 L554 590 L546 598 L540 608 L531 617 " +
            "L525 627 L514 638 L495 639 L487 643 L480 650 L475 661 L477 674 " +
            "L487 686 L495 690 L720 690 L748 682 L765 673 L781 660 L795 645 " +
            "L806 626 L816 591 L816 569 L814 566 L814 557 Z " +
            "M757 552 L762 570 L761 598 L748 620 L742 626 L727 635 L712 639 " +
            "L590 639 L584 637 L661 539 L669 531 L680 525 L695 520 L709 520 " +
            "L724 524 L740 533 Z " +
            "M540 323 L527 319 L288 319 L285 317 L276 317 L273 319 L257 319 " +
            "L254 321 L249 321 L231 329 L214 343 L205 353 L195 373 L195 379 " +
            "L191 389 L191 448 L199 468 L207 476 L215 480 L227 483 L281 484 " +
            "L281 512 L283 515 L281 520 L281 621 L287 644 L293 656 L311 676 " +
            "L340 689 L353 691 L374 690 L388 686 L405 677 L423 659 L432 642 " +
            "L436 624 L436 484 L481 483 L492 478 L500 468 L502 462 L502 449 " +
            "L496 437 L484 429 L450 427 L447 429 L425 429 L414 433 L405 439 " +
            "L391 453 L381 475 L381 620 L377 630 L370 636 L364 639 L355 639 " +
            "L343 631 L336 616 L336 465 L340 449 L349 429 L345 427 L246 427 " +
            "L244 422 L244 401 L249 388 L259 377 L271 372 L514 372 L522 375 " +
            "L532 383 L538 399 L539 572 L583 517 L592 503 L592 387 L590 384 " +
            "L590 377 L578 351 L562 335 Z";

        using var path = SKPath.ParseSvgPathData(taboorMarkSvgPath);
        if (path is not null)
        {
            path.FillType = SKPathFillType.EvenOdd;
            var glyphSize = boxSize * 0.72f;
            var pad = (boxSize - glyphSize) / 2f;
            var scale = glyphSize / 1024f;

            canvas.Save();
            canvas.Translate(x + pad, y + pad);
            canvas.Scale(scale, scale);
            using var whitePaint = new SKPaint { Color = SKColors.White, Style = SKPaintStyle.Fill, IsAntialias = true };
            canvas.DrawPath(path, whitePaint);
            canvas.Restore();
        }
    }

    private static List<string> WrapText(string text, int maxCharsPerLine)
    {
        if (string.IsNullOrWhiteSpace(text))
            return [string.Empty];

        var words = text.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var lines = new List<string>();
        var current = string.Empty;

        foreach (var word in words)
        {
            if (current.Length == 0)
            {
                current = word;
            }
            else if (current.Length + 1 + word.Length <= maxCharsPerLine)
            {
                current = $"{current} {word}";
            }
            else
            {
                lines.Add(current);
                current = word;
            }
        }

        if (current.Length > 0)
        {
            lines.Add(current);
        }

        return lines;
    }
}
