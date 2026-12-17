using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Exports.Common;
using Taboor_Domain.Entities;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Exports.Providers;

public sealed class BillingExportProvider(
    IApplicationDbContext context,
    IBillingSettingsService billingSettingsService) : IExportDatasetProvider
{
    public string ModuleKey => "billing";
    public IReadOnlyList<string> RequiredPermissions => [Permissions.Billing.Export];
    public bool SupportsCompleteReport => true;
    public bool SupportsCharts => false;

    public IReadOnlyList<ExportColumnDefinition> GetColumns(ExportExecutionContext exec)
    {
        var isAr = exec.Language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        var subTab = (exec.Parameters.SubTab ?? "payments").Trim().ToLowerInvariant();

        return subTab switch
        {
            "invoices" =>
            [
                new("invoiceNumber", isAr ? "رقم الفاتورة" : "Invoice #"),
                new("tenantName", isAr ? "المنشأة" : "Tenant"),
                new("status", isAr ? "الحالة" : "Status"),
                new("purpose", isAr ? "الغرض" : "Purpose"),
                new("currency", isAr ? "العملة" : "Currency"),
                new("totalAmount", isAr ? "الإجمالي" : "Total", "currency"),
                new("outstandingBalance", isAr ? "المتبقي" : "Outstanding", "currency"),
                new("issuedAtUtc", isAr ? "تاريخ الإصدار" : "Issued At", "date")
            ],
            "refunds" =>
            [
                new("id", isAr ? "معرف الاسترداد" : "Refund ID"),
                new("tenantName", isAr ? "المنشأة" : "Tenant"),
                new("invoiceNumber", isAr ? "رقم الفاتورة" : "Invoice #"),
                new("status", isAr ? "الحالة" : "Status"),
                new("currency", isAr ? "العملة" : "Currency"),
                new("amount", isAr ? "المبلغ" : "Amount", "currency"),
                new("reason", isAr ? "السبب" : "Reason"),
                new("requestedAtUtc", isAr ? "تاريخ الطلب" : "Requested At", "date")
            ],
            _ =>
            [
                new("internalReference", isAr ? "المرجع" : "Reference"),
                new("tenantName", isAr ? "المنشأة" : "Tenant"),
                new("gatewayKey", isAr ? "البوابة / الطريقة" : "Gateway / Method"),
                new("status", isAr ? "الحالة" : "Status"),
                new("currency", isAr ? "العملة" : "Currency"),
                new("amount", isAr ? "المبلغ" : "Amount", "currency"),
                new("paidAtUtc", isAr ? "تاريخ الدفع" : "Paid At", "date")
            ]
        };
    }

    public async Task<int> EstimateRecordCountAsync(ExportExecutionContext exec, CancellationToken ct)
    {
        var (env, fromUtc, toUtc) = await ResolveWindowAsync(exec, ct);
        var subTab = (exec.Parameters.SubTab ?? "payments").Trim().ToLowerInvariant();

        return subTab switch
        {
            "invoices" => await context.BillingInvoices.AsNoTracking()
                .CountAsync(i => i.Environment == env && i.CreatedAtUtc >= fromUtc && i.CreatedAtUtc <= toUtc, ct),
            "refunds" => await context.BillingRefunds.AsNoTracking()
                .CountAsync(r => r.Environment == env && r.RequestedAtUtc >= fromUtc && r.RequestedAtUtc <= toUtc, ct),
            _ => await context.BillingPayments.AsNoTracking()
                .CountAsync(p => p.Environment == env && (p.PaidAtUtc ?? p.CreatedAtUtc) >= fromUtc && (p.PaidAtUtc ?? p.CreatedAtUtc) <= toUtc, ct)
        };
    }

    public async Task<ExportDatasetResult> BuildDatasetAsync(
        ExportExecutionContext exec,
        Action<int, int>? onProgress,
        CancellationToken ct)
    {
        var isAr = exec.Language.StartsWith("ar", StringComparison.OrdinalIgnoreCase);
        var (env, fromUtc, toUtc) = await ResolveWindowAsync(exec, ct);
        var subTab = (exec.Parameters.SubTab ?? "payments").Trim().ToLowerInvariant();
        var columns = GetColumns(exec);

        var maxRows = exec.Scope == ExportScope.CurrentPage
            ? Math.Clamp(exec.Parameters.PageSize, 1, 200)
            : 5000;
        var skip = exec.Scope == ExportScope.CurrentPage
            ? Math.Max(0, (exec.Parameters.PageNumber - 1) * maxRows)
            : 0;

        var rows = new List<IReadOnlyDictionary<string, object?>>();
        int totalMatched;

        if (subTab == "invoices")
        {
            var q = context.BillingInvoices.AsNoTracking()
                .Where(i => i.Environment == env && i.CreatedAtUtc >= fromUtc && i.CreatedAtUtc <= toUtc);
            totalMatched = await q.CountAsync(ct);
            var list = await q.OrderByDescending(i => i.CreatedAtUtc)
                .Skip(skip).Take(maxRows)
                .Select(i => new
                {
                    i.InvoiceNumber,
                    TenantName = i.Tenant.Name,
                    i.Status,
                    i.Purpose,
                    i.Currency,
                    i.Total,
                    i.OutstandingBalance,
                    i.IssuedAtUtc
                })
                .ToListAsync(ct);

            foreach (var item in list)
            {
                rows.Add(new Dictionary<string, object?>
                {
                    ["invoiceNumber"] = SpreadsheetSanitizer.SanitizeText(item.InvoiceNumber),
                    ["tenantName"] = SpreadsheetSanitizer.SanitizeText(item.TenantName),
                    ["status"] = item.Status.ToString(),
                    ["purpose"] = item.Purpose.ToString(),
                    ["currency"] = item.Currency,
                    ["totalAmount"] = item.Total,
                    ["outstandingBalance"] = item.OutstandingBalance,
                    ["issuedAtUtc"] = item.IssuedAtUtc
                });
            }
        }
        else if (subTab == "refunds")
        {
            var q = context.BillingRefunds.AsNoTracking()
                .Where(r => r.Environment == env && r.RequestedAtUtc >= fromUtc && r.RequestedAtUtc <= toUtc);
            totalMatched = await q.CountAsync(ct);
            var list = await q.OrderByDescending(r => r.RequestedAtUtc)
                .Skip(skip).Take(maxRows)
                .Select(r => new
                {
                    r.Id,
                    TenantName = r.Tenant.Name,
                    InvoiceNumber = r.Invoice != null ? r.Invoice.InvoiceNumber : null,
                    r.Status,
                    r.Currency,
                    r.Amount,
                    r.Reason,
                    r.RequestedAtUtc
                })
                .ToListAsync(ct);

            foreach (var item in list)
            {
                rows.Add(new Dictionary<string, object?>
                {
                    ["id"] = item.Id.ToString(),
                    ["tenantName"] = SpreadsheetSanitizer.SanitizeText(item.TenantName),
                    ["invoiceNumber"] = SpreadsheetSanitizer.SanitizeText(item.InvoiceNumber),
                    ["status"] = item.Status.ToString(),
                    ["currency"] = item.Currency,
                    ["amount"] = item.Amount,
                    ["reason"] = SpreadsheetSanitizer.SanitizeText(item.Reason),
                    ["requestedAtUtc"] = item.RequestedAtUtc
                });
            }
        }
        else
        {
            var q = context.BillingPayments.AsNoTracking()
                .Where(p => p.Environment == env && (p.PaidAtUtc ?? p.CreatedAtUtc) >= fromUtc && (p.PaidAtUtc ?? p.CreatedAtUtc) <= toUtc);
            totalMatched = await q.CountAsync(ct);
            var list = await q.OrderByDescending(p => p.PaidAtUtc ?? p.CreatedAtUtc)
                .Skip(skip).Take(maxRows)
                .Select(p => new
                {
                    p.InternalReference,
                    TenantName = p.Tenant.Name,
                    Method = p.ManualPaymentMethod.HasValue ? $"Manual:{p.ManualPaymentMethod}" : p.GatewayKey,
                    p.Status,
                    p.Currency,
                    p.Amount,
                    PaidAt = p.PaidAtUtc ?? p.CreatedAtUtc
                })
                .ToListAsync(ct);

            foreach (var item in list)
            {
                rows.Add(new Dictionary<string, object?>
                {
                    ["internalReference"] = SpreadsheetSanitizer.SanitizeText(item.InternalReference),
                    ["tenantName"] = SpreadsheetSanitizer.SanitizeText(item.TenantName),
                    ["gatewayKey"] = SpreadsheetSanitizer.SanitizeText(item.Method),
                    ["status"] = item.Status.ToString(),
                    ["currency"] = item.Currency,
                    ["amount"] = item.Amount,
                    ["paidAtUtc"] = item.PaidAt
                });
            }
        }

        onProgress?.Invoke(rows.Count, totalMatched);

        return new ExportDatasetResult(
            Title: isAr ? "تقرير الفوترة والمدفوعات" : "Billing & Payments Export",
            Subtitle: isAr ? $"القسم: {subTab}" : $"Dataset: {subTab}",
            DateRangeLabel: $"{fromUtc:yyyy-MM-dd} - {toUtc:yyyy-MM-dd}",
            Kpis: [new(isAr ? "عدد السجلات" : "Records", totalMatched.ToString())],
            Charts: [],
            Columns: columns,
            Rows: rows,
            TotalMatchedRecords: totalMatched);
    }

    private async Task<(BillingEnvironment Env, DateTime FromUtc, DateTime ToUtc)> ResolveWindowAsync(
        ExportExecutionContext exec,
        CancellationToken ct)
    {
        var settings = await billingSettingsService.GetAuthoritativeAsync(ct);
        var env = settings.ActiveEnvironment;
        if (exec.Parameters.Filters.TryGetValue("environment", out var envRaw)
            && Enum.TryParse<BillingEnvironment>(envRaw, true, out var parsedEnv))
        {
            env = parsedEnv;
        }

        var fromUtc = exec.Parameters.StartDate.HasValue
            ? exec.Parameters.StartDate.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc)
            : DateTime.UtcNow.AddDays(-30);
        var toUtc = exec.Parameters.EndDate.HasValue
            ? exec.Parameters.EndDate.Value.ToDateTime(TimeOnly.MaxValue, DateTimeKind.Utc)
            : DateTime.UtcNow;

        return (env, fromUtc, toUtc);
    }
}
