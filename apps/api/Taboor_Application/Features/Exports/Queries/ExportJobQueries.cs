using System.Globalization;
using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Features.Exports.Commands;
using Taboor_Application.Features.Exports.Common;
using Taboor_Application.Features.Exports.DTOs;
using Taboor_Application.Features.History.Registry;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.ServiceInterfaces;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Exports.Queries;

public sealed record GetExportMetadataQuery(string ModuleKey, string? SubTab = null) : IRequest<ExportMetadataDto>;

public sealed class GetExportMetadataQueryHandler(
    IApplicationDbContext context,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService,
    IEnumerable<IExportDatasetProvider> providers) : IRequestHandler<GetExportMetadataQuery, ExportMetadataDto>
{
    public async Task<ExportMetadataDto> Handle(GetExportMetadataQuery request, CancellationToken ct)
    {
        var (isAdmin, perms, displayName) = await ExportAuthorizationHelper.ResolveUserAccessAsync(
            context, currentUserService, permissionService, ct);

        var provider = providers.FirstOrDefault(p => p.ModuleKey.Equals(request.ModuleKey.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw AppException.NotFound($"Export module '{request.ModuleKey}' not found.");

        ExportAuthorizationHelper.EnsureProviderAuthorized(provider, isAdmin, perms);

        var execCtx = new ExportExecutionContext(
            currentUserService.UserId!,
            displayName,
            provider.ModuleKey,
            ExportFormat.Excel,
            ExportScope.FilteredTable,
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName,
            new ExportRequestParameters { SubTab = request.SubTab },
            perms,
            isAdmin);

        var cols = provider.GetColumns(execCtx)
            .Where(c => isAdmin || string.IsNullOrEmpty(c.RequiredSensitivePermission) || perms.Contains(c.RequiredSensitivePermission))
            .Select(c => new ExportColumnDto(c.Key, c.Label, c.DataType, c.IsDefault))
            .ToList();

        var scopes = provider.SupportsCompleteReport
            ? new[] { ExportScope.CompleteReport, ExportScope.FilteredTable, ExportScope.CurrentPage }
            : new[] { ExportScope.FilteredTable, ExportScope.CurrentPage };

        return new ExportMetadataDto(
            provider.ModuleKey,
            provider.SupportsCompleteReport,
            provider.SupportsCharts,
            [ExportFormat.Excel, ExportFormat.Pdf, ExportFormat.Word, ExportFormat.Csv],
            scopes,
            cols);
    }
}
