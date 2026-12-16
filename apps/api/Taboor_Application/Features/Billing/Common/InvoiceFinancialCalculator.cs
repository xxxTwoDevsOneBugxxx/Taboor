using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.Common;

public sealed record InvoiceLineCalculationInput(
    string DescriptionEn,
    string DescriptionAr,
    int Quantity,
    decimal UnitPrice,
    decimal DiscountAmount = 0m,
    int? PlanId = null,
    Guid? PlanPriceId = null);

public sealed record CalculatedInvoiceLine(
    string DescriptionEn,
    string DescriptionAr,
    int Quantity,
    decimal UnitPrice,
    decimal LineGross,
    decimal DiscountAmount,
    decimal TaxAmount,
    decimal LineTotal,
    int? PlanId,
    Guid? PlanPriceId);

public sealed record InvoiceCalculationResult(
    decimal Subtotal,
    decimal DiscountTotal,
    decimal TaxableAmount,
    decimal TaxTotal,
    decimal Total,
    bool IsTaxInclusive,
    decimal TaxRateSnapshot,
    IReadOnlyList<CalculatedInvoiceLine> Lines);

/// <summary>
/// Centralized, deterministic invoice financial calculation engine.
/// Uses decimal arithmetic, BillingMoney rounding, and tax-inclusive extraction without penny drift.
/// </summary>
public static class InvoiceFinancialCalculator
{
    public static InvoiceCalculationResult Calculate(
        IReadOnlyList<InvoiceLineCalculationInput> lines,
        bool taxEnabled,
        bool isTaxInclusive,
        decimal taxRatePercent,
        decimal invoiceLevelDiscount = 0m,
        bool isComplimentary = false)
    {
        if (lines is null || lines.Count == 0)
            throw new ArgumentException("At least one line item is required.", nameof(lines));
        if (taxRatePercent < 0m || taxRatePercent > 100m)
            throw new ArgumentOutOfRangeException(nameof(taxRatePercent), "Tax rate must be between 0 and 100.");

        var normalizedInvoiceDiscount = BillingMoney.RequireNonNegative(invoiceLevelDiscount, nameof(invoiceLevelDiscount));
        var effectiveTaxRate = (taxEnabled && !isComplimentary) ? BillingMoney.Round(taxRatePercent) : 0m;

        var preLines = new List<(InvoiceLineCalculationInput Input, decimal Gross, decimal Discount, decimal NetAfterDiscount)>(lines.Count);
        decimal subtotal = 0m;
        decimal lineDiscountTotal = 0m;

        foreach (var line in lines)
        {
            if (line.Quantity <= 0)
                throw new ArgumentOutOfRangeException(nameof(lines), "Line quantity must be positive.");

            var unit = BillingMoney.RequireNonNegative(line.UnitPrice, nameof(line.UnitPrice));
            var disc = BillingMoney.RequireNonNegative(line.DiscountAmount, nameof(line.DiscountAmount));
            var gross = BillingMoney.Round(unit * line.Quantity);

            if (disc > gross)
                throw new ArgumentOutOfRangeException(nameof(lines), "Line discount cannot exceed line gross amount.");

            var net = BillingMoney.Round(gross - disc);
            subtotal = BillingMoney.Round(subtotal + gross);
            lineDiscountTotal = BillingMoney.Round(lineDiscountTotal + disc);
            preLines.Add((line, gross, disc, net));
        }

        var netBeforeInvoiceDiscount = BillingMoney.Round(subtotal - lineDiscountTotal);
        if (normalizedInvoiceDiscount > netBeforeInvoiceDiscount)
            throw new ArgumentOutOfRangeException(nameof(invoiceLevelDiscount), "Invoice discount cannot exceed net line total.");

        decimal totalDiscount;
        decimal netPayableBase;

        if (isComplimentary)
        {
            totalDiscount = subtotal;
            netPayableBase = 0m;
        }
        else
        {
            totalDiscount = BillingMoney.Round(lineDiscountTotal + normalizedInvoiceDiscount);
            netPayableBase = BillingMoney.Round(subtotal - totalDiscount);
        }

        decimal taxableAmount;
        decimal taxTotal;
        decimal total;

        if (isComplimentary || netPayableBase == 0m)
        {
            taxableAmount = 0m;
            taxTotal = 0m;
            total = 0m;
        }
        else if (effectiveTaxRate == 0m)
        {
            taxableAmount = netPayableBase;
            taxTotal = 0m;
            total = netPayableBase;
        }
        else if (isTaxInclusive)
        {
            total = netPayableBase;
            taxableAmount = BillingMoney.Round(total / (1m + (effectiveTaxRate / 100m)));
            taxTotal = BillingMoney.Round(total - taxableAmount);
        }
        else
        {
            taxableAmount = netPayableBase;
            taxTotal = BillingMoney.Round(taxableAmount * (effectiveTaxRate / 100m));
            total = BillingMoney.Round(taxableAmount + taxTotal);
        }

        // Distribute invoice-level discount & tax deterministically across lines so line totals reconcile.
        var calculatedLines = new List<CalculatedInvoiceLine>(preLines.Count);
        decimal remainingTaxToDistribute = taxTotal;
        decimal remainingExtraDiscount = isComplimentary ? (subtotal - lineDiscountTotal) : normalizedInvoiceDiscount;
        var lastPositiveIdx = preLines.FindLastIndex(x => x.NetAfterDiscount > 0m);

        for (var i = 0; i < preLines.Count; i++)
        {
            var (input, gross, disc, net) = preLines[i];
            decimal extraDisc = 0m;

            if (remainingExtraDiscount > 0m && netBeforeInvoiceDiscount > 0m && net > 0m)
            {
                extraDisc = i == lastPositiveIdx
                    ? Math.Min(net, remainingExtraDiscount)
                    : BillingMoney.Round(remainingExtraDiscount * (net / netBeforeInvoiceDiscount));
                extraDisc = Math.Min(net, extraDisc);
                remainingExtraDiscount = BillingMoney.Round(remainingExtraDiscount - extraDisc);
            }

            var effectiveLineDiscount = BillingMoney.Round(disc + extraDisc);
            var lineNet = BillingMoney.Round(gross - effectiveLineDiscount);

            decimal lineTax = 0m;
            if (taxTotal > 0m && netPayableBase > 0m && lineNet > 0m)
            {
                lineTax = i == lastPositiveIdx
                    ? remainingTaxToDistribute
                    : BillingMoney.Round(taxTotal * (lineNet / netPayableBase));
                lineTax = Math.Min(lineTax, remainingTaxToDistribute);
                remainingTaxToDistribute = BillingMoney.Round(remainingTaxToDistribute - lineTax);
            }

            var lineTotal = isTaxInclusive
                ? lineNet
                : BillingMoney.Round(lineNet + lineTax);

            calculatedLines.Add(new CalculatedInvoiceLine(
                input.DescriptionEn.Trim(),
                input.DescriptionAr.Trim(),
                input.Quantity,
                BillingMoney.Round(input.UnitPrice),
                gross,
                effectiveLineDiscount,
                lineTax,
                lineTotal,
                input.PlanId,
                input.PlanPriceId));
        }

        return new InvoiceCalculationResult(
            subtotal,
            totalDiscount,
            taxableAmount,
            taxTotal,
            total,
            isTaxInclusive,
            effectiveTaxRate,
            calculatedLines);
    }
}
