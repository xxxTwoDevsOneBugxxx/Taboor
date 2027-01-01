using System.Globalization;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Exports.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Exports.Commands;

public sealed record DownloadExportCommand(
    string ModuleKey,
    ExportFormat Format,
    ExportScope Scope,
    string Language,
    ExportRequestParameters Parameters
) : IRequest<ExportDownloadResult>;

public sealed class DownloadExportCommandValidator : AbstractValidator<DownloadExportCommand>
{
    public DownloadExportCommandValidator()
    {
        RuleFor(x => x.ModuleKey).NotEmpty().MaximumLength(80);
        RuleFor(x => x.Format).IsInEnum();
        RuleFor(x => x.Scope).IsInEnum();
        RuleFor(x => x.Parameters).NotNull();
    }
}

public static class ExportAuthorizationHelper
{
    public static async Task<(bool IsAdmin, IReadOnlySet<string> Permissions, string DisplayName)> ResolveUserAccessAsync(
        IApplicationDbContext context,
        ICurrentUserService currentUserService,
        IPlatformPermissionService permissionService,
        CancellationToken ct)
    {
        var userId = currentUserService.UserId;
        if (string.IsNullOrWhiteSpace(userId) || !currentUserService.IsAuthenticated)
        {
            throw AppException.Unauthorized("Authentication is required.");
        }

        var isAdmin = await permissionService.IsPlatformAdminAsync(userId, ct);
        var perms = isAdmin
            ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            : await permissionService.GetEffectivePermissionsAsync(userId, ct);

        var name = await context.ApplicationUsers
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => u.FullName ?? u.Email)
            .FirstOrDefaultAsync(ct) ?? userId;

        return (isAdmin, perms, name);
    }

    public static void EnsureProviderAuthorized(
        IExportDatasetProvider provider,
        bool isAdmin,
        IReadOnlySet<string> permissions)
    {
        if (isAdmin) return;
        foreach (var req in provider.RequiredPermissions)
        {
            if (!permissions.Contains(req))
            {
                throw AppException.Forbidden($"Missing required export permission: {req}");
            }
        }
    }

    public static void EnsureSelectedColumnsAuthorized(
        IExportDatasetProvider provider,
        string userId,
        string displayName,
        string language,
        ExportRequestParameters parameters,
        bool isAdmin,
        IReadOnlySet<string> permissions)
    {
        if (parameters.SelectedColumns.Count == 0) return;

        var execCtx = new ExportExecutionContext(
            userId, displayName, provider.ModuleKey, ExportFormat.Excel, ExportScope.FilteredTable,
            language, parameters, permissions, isAdmin);
        var authorizedKeys = provider.GetColumns(execCtx)
            .Where(c => isAdmin || string.IsNullOrEmpty(c.RequiredSensitivePermission) || permissions.Contains(c.RequiredSensitivePermission))
            .Select(c => c.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var col in parameters.SelectedColumns)
        {
            if (!authorizedKeys.Contains(col))
            {
                throw AppException.Forbidden($"Column '{col}' is invalid or no longer authorized.");
            }
        }
    }
}

public sealed class DownloadExportCommandHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IEnumerable<IExportDatasetProvider> providers,
    IEnumerable<IExportFileGenerator> generators,
    IAuditLogService auditLogService,
    IReportLocalizer localizer,
    ILogger<DownloadExportCommandHandler> logger) : IRequestHandler<DownloadExportCommand, ExportDownloadResult>
{
    public const int MaxPdfRows = 2_000;
    public const int MaxWordRows = 2_000;
    public const int MaxExcelRows = 25_000;
    public const int MaxCsvRows = 50_000;

    public static int GetMaxRowsForFormat(ExportFormat format) => format switch
    {
        ExportFormat.Pdf => MaxPdfRows,
        ExportFormat.Word => MaxWordRows,
        ExportFormat.Excel => MaxExcelRows,
        ExportFormat.Csv => MaxCsvRows,
        _ => MaxExcelRows
    };

    public async Task<ExportDownloadResult> Handle(DownloadExportCommand request, CancellationToken ct)
    {
        var (isAdmin, perms, displayName) = await ExportAuthorizationHelper.ResolveUserAccessAsync(
            context, currentUserService, permissionService, ct);

        var userId = currentUserService.UserId!;
        var lang = string.IsNullOrWhiteSpace(request.Language) ? "en" : request.Language.Trim().ToLowerInvariant();
        if (lang.Length > 10) lang = lang[..10];

        var previousCulture = CultureInfo.CurrentCulture;
        var previousUiCulture = CultureInfo.CurrentUICulture;

        try
        {
            var culture = new CultureInfo(lang.StartsWith("ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en");
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            var provider = providers.FirstOrDefault(p => p.ModuleKey.Equals(request.ModuleKey.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw AppException.NotFound($"Export module '{request.ModuleKey}' not found.");

            ExportAuthorizationHelper.EnsureProviderAuthorized(provider, isAdmin, perms);

            var generator = generators.FirstOrDefault(g => g.Format == request.Format)
                ?? throw AppException.Validation($"Unsupported export format: {request.Format}");

            if (request.Format == ExportFormat.Csv && request.Scope == ExportScope.CompleteReport)
            {
                throw AppException.Validation("Complete report export is not supported for CSV format.");
            }

            if (request.Scope == ExportScope.CompleteReport && !provider.SupportsCompleteReport)
            {
                throw AppException.Validation(localizer.Get("ExportInvalidScopeForModule"));
            }

            ExportAuthorizationHelper.EnsureSelectedColumnsAuthorized(
                provider, userId, displayName, lang, request.Parameters, isAdmin, perms);

            var execCtx = new ExportExecutionContext(
                userId,
                displayName,
                provider.ModuleKey,
                request.Format,
                request.Scope,
                lang,
                request.Parameters,
                perms,
                isAdmin);

            var maxRows = GetMaxRowsForFormat(request.Format);
            var estimatedCount = await provider.EstimateRecordCountAsync(execCtx, ct);
            if (estimatedCount > maxRows)
            {
                throw AppException.Validation(localizer.Format(
                    "ExportRowLimitExceeded",
                    request.Format.ToString(),
                    estimatedCount,
                    maxRows));
            }

            var dataset = await provider.BuildDatasetAsync(execCtx, null, ct);
            ct.ThrowIfCancellationRequested();

            if (dataset.Rows.Count > maxRows)
            {
                throw AppException.Validation(localizer.Format(
                    "ExportRowLimitExceeded",
                    request.Format.ToString(),
                    dataset.Rows.Count,
                    maxRows));
            }

            var authorizedCols = dataset.Columns
                .Where(c => isAdmin || string.IsNullOrEmpty(c.RequiredSensitivePermission) || perms.Contains(c.RequiredSensitivePermission))
                .ToList();

            List<ExportColumnDefinition> selectedCols;
            if (request.Parameters.SelectedColumns.Count > 0)
            {
                var selectedSet = request.Parameters.SelectedColumns.ToHashSet(StringComparer.OrdinalIgnoreCase);
                selectedCols = authorizedCols.Where(c => selectedSet.Contains(c.Key)).ToList();
                if (selectedCols.Count == 0) selectedCols = authorizedCols;
            }
            else
            {
                selectedCols = authorizedCols;
            }

            var generatedAtUtc = DateTime.UtcNow;
            var document = new ExportFileDocument(
                dataset.Title,
                dataset.Subtitle,
                dataset.DateRangeLabel,
                displayName,
                generatedAtUtc,
                lang.StartsWith("ar", StringComparison.OrdinalIgnoreCase),
                request.Parameters.IncludeCharts && provider.SupportsCharts && request.Scope == ExportScope.CompleteReport,
                request.Scope,
                dataset.Kpis,
                dataset.Charts,
                selectedCols,
                dataset.Rows);

            byte[] bytes;
            try
            {
                bytes = await generator.GenerateAsync(document, ct);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (AppException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Direct export generation failed for module {ModuleKey} format {Format}.", provider.ModuleKey, request.Format);
                throw AppException.Validation(localizer.Get("ExportGenerationFailed"));
            }

            ct.ThrowIfCancellationRequested();

            // Revalidate permissions after generation to prevent delivery if revoked mid-flight
            var latestIsAdmin = await permissionService.IsPlatformAdminAsync(userId, ct);
            var latestPerms = latestIsAdmin
                ? new HashSet<string>(StringComparer.OrdinalIgnoreCase)
                : await permissionService.GetEffectivePermissionsAsync(userId, ct);
            ExportAuthorizationHelper.EnsureProviderAuthorized(provider, latestIsAdmin, latestPerms);
            ExportAuthorizationHelper.EnsureSelectedColumnsAuthorized(
                provider, userId, displayName, lang, request.Parameters, latestIsAdmin, latestPerms);

            var isReport = provider.ModuleKey.StartsWith("reports.", StringComparison.OrdinalIgnoreCase);
            var eventKey = isReport ? HistoryEventKeys.ReportExported : HistoryEventKeys.ModuleExported;
            var actionName = isReport ? "Reports.Exported" : "Exports.ModuleExported";

            await auditLogService.WriteAsync(new AuditLogEntry(
                Action: actionName,
                EntityType: "ExportJob",
                EntityId: Guid.NewGuid().ToString(),
                ActorUserIdOverride: userId,
                EventKey: eventKey,
                ActionKey: HistoryActionKeys.Create,
                ModuleKey: HistoryModuleKeys.Reports,
                Scope: HistoryScope.Platform,
                ResourceNameSnapshot: provider.ModuleKey,
                NewValues: new Dictionary<string, object?>
                {
                    ["moduleKey"] = provider.ModuleKey,
                    ["format"] = request.Format.ToString(),
                    ["scope"] = request.Scope.ToString(),
                    ["language"] = lang,
                    ["dateRange"] = dataset.DateRangeLabel,
                    ["selectedColumns"] = selectedCols.Select(c => c.Key).ToArray(),
                    ["exportedRecordCount"] = dataset.Rows.Count,
                    ["filters"] = request.Parameters.Filters
                },
                Metadata: new Dictionary<string, object?>
                {
                    ["delivery"] = "direct_download",
                    ["serverGenerated"] = true,
                    ["generatedAtUtc"] = generatedAtUtc
                }), saveChanges: false, ct);

            await context.SaveChangesAsync(ct);

            var safeBase = SpreadsheetSanitizer.SanitizeFileName(provider.ModuleKey);
            var fileName = $"{safeBase}_{generatedAtUtc:yyyyMMdd_HHmmss}.{generator.FileExtension}";

            return new ExportDownloadResult(bytes, generator.ContentType, fileName);
        }
        finally
        {
            CultureInfo.CurrentCulture = previousCulture;
            CultureInfo.CurrentUICulture = previousUiCulture;
        }
    }
}
