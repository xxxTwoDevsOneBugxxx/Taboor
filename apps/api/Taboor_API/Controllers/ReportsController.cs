using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Taboor_Application.Common;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Security;
using Taboor_Application.Features.Reports.Common;
using Taboor_Application.Features.Reports.DTOs;
using Taboor_Application.Features.Reports.Queries.GetCommercialReport;
using Taboor_Application.Features.Reports.Queries.GetFeaturesReport;
using Taboor_Application.Features.Reports.Queries.GetPlansReport;
using Taboor_Application.Features.Reports.Queries.GetReportsLanding;
using Taboor_Application.Features.Reports.Queries.GetSubscriptionsReport;
using Taboor_Application.Features.Reports.Queries.GetTenantsReport;
using Taboor_Application.Features.Reports.Queries.GetUsersReport;
using Taboor_Domain.Entities;

namespace Taboor_API.Controllers;

[Route("api/platform/reports")]
[ApiController]
[Authorize(Policy = Permissions.Reports.View)]
public sealed class ReportsController(ISender sender) : ControllerBase
{
    [HttpGet("landing")]
    public async Task<IActionResult> GetLanding(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] bool compare = true,
        CancellationToken ct = default)
    {
        var result = await sender.Send(new GetReportsLandingQuery(preset, startDate, endDate, compare), ct);
        return Ok(ApiResponse<ReportsLandingDto>.SuccessResponse(result));
    }

    [HttpGet("tenants")]
    [Authorize(Policy = Permissions.Reports.ViewTenants)]
    public async Task<IActionResult> GetTenantsReport(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] bool compare = true,
        [FromQuery] TenantStatus? status = null,
        [FromQuery] BusinessCategory? category = null,
        [FromQuery] int? planId = null,
        [FromQuery] string? branchSizeBucket = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetTenantsReportQuery(preset, startDate, endDate, compare, status, category, planId, branchSizeBucket), ct);
        return Ok(ApiResponse<TenantsReportDto>.SuccessResponse(result));
    }

    [HttpGet("tenants/table")]
    [Authorize(Policy = Permissions.Reports.ViewTenants)]
    public async Task<IActionResult> GetTenantsTable(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] TenantStatus? status = null,
        [FromQuery] BusinessCategory? category = null,
        [FromQuery] int? planId = null,
        [FromQuery] string? branchSizeBucket = null,
        [FromQuery] string? search = null,
        [FromQuery] string? sortBy = "createdAt",
        [FromQuery] bool sortDescending = true,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetTenantsReportTableQuery(preset, startDate, endDate, status, category, planId, branchSizeBucket, search, sortBy, sortDescending, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<TenantReportRowDto>>.PagedSuccess(result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("subscriptions")]
    [Authorize(Policy = Permissions.Reports.ViewSubscriptions)]
    public async Task<IActionResult> GetSubscriptionsReport(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] bool compare = true,
        [FromQuery] SubscriptionStatus? status = null,
        [FromQuery] BillingCycle? billingCycle = null,
        [FromQuery] int? planId = null,
        [FromQuery] bool? cancelAtPeriodEnd = null,
        [FromQuery] int expiringSoonDays = 7,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetSubscriptionsReportQuery(preset, startDate, endDate, compare, status, billingCycle, planId, cancelAtPeriodEnd, expiringSoonDays), ct);
        return Ok(ApiResponse<SubscriptionsReportDto>.SuccessResponse(result));
    }

    [HttpGet("subscriptions/table")]
    [Authorize(Policy = Permissions.Reports.ViewSubscriptions)]
    public async Task<IActionResult> GetSubscriptionsTable(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] SubscriptionStatus? status = null,
        [FromQuery] BillingCycle? billingCycle = null,
        [FromQuery] int? planId = null,
        [FromQuery] bool? cancelAtPeriodEnd = null,
        [FromQuery] string? search = null,
        [FromQuery] string? sortBy = "createdAt",
        [FromQuery] bool sortDescending = true,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetSubscriptionsReportTableQuery(preset, startDate, endDate, status, billingCycle, planId, cancelAtPeriodEnd, search, sortBy, sortDescending, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<SubscriptionReportRowDto>>.PagedSuccess(result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("plans")]
    [Authorize(Policy = Permissions.Reports.ViewPlans)]
    public async Task<IActionResult> GetPlansReport(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] bool compare = true,
        [FromQuery] int? planId = null,
        [FromQuery] decimal approachingThresholdPercent = 80m,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlansReportQuery(preset, startDate, endDate, compare, planId, approachingThresholdPercent), ct);
        return Ok(ApiResponse<PlansReportDto>.SuccessResponse(result));
    }

    [HttpGet("plans/utilization")]
    [Authorize(Policy = Permissions.Reports.ViewPlans)]
    public async Task<IActionResult> GetPlansUtilization(
        [FromQuery] int? planId = null,
        [FromQuery] string? search = null,
        [FromQuery] decimal approachingThresholdPercent = 80m,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetPlansReportUtilizationQuery(planId, search, approachingThresholdPercent, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<TenantQuotaUtilizationRowDto>>.PagedSuccess(result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("users")]
    [Authorize(Policy = Permissions.Reports.ViewUsers)]
    public async Task<IActionResult> GetUsersReport(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] bool compare = true,
        [FromQuery] string? accountStatus = null,
        [FromQuery] string? roleName = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetUsersReportQuery(preset, startDate, endDate, compare, accountStatus, roleName), ct);
        return Ok(ApiResponse<UsersReportDto>.SuccessResponse(result));
    }

    [HttpGet("users/table")]
    [Authorize(Policy = Permissions.Reports.ViewUsers)]
    public async Task<IActionResult> GetUsersTable(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] string? accountStatus = null,
        [FromQuery] string? roleName = null,
        [FromQuery] string? search = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetUsersReportTableQuery(preset, startDate, endDate, accountStatus, roleName, search, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<UserReportRowDto>>.PagedSuccess(result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("features")]
    [Authorize(Policy = Permissions.Reports.ViewFeatures)]
    public async Task<IActionResult> GetFeaturesReport(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] bool compare = true,
        [FromQuery] string? category = null,
        [FromQuery] FeatureLifecycleStatus? lifecycleStatus = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetFeaturesReportQuery(preset, startDate, endDate, compare, category, lifecycleStatus), ct);
        return Ok(ApiResponse<FeaturesReportDto>.SuccessResponse(result));
    }

    [HttpGet("features/table")]
    [Authorize(Policy = Permissions.Reports.ViewFeatures)]
    public async Task<IActionResult> GetFeaturesTable(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] string? category = null,
        [FromQuery] FeatureLifecycleStatus? lifecycleStatus = null,
        [FromQuery] string? search = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetFeaturesReportTableQuery(preset, startDate, endDate, category, lifecycleStatus, search, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<FeatureReportRowDto>>.PagedSuccess(result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }

    [HttpGet("commercial")]
    [Authorize(Policy = Permissions.Reports.ViewCommercial)]
    public async Task<IActionResult> GetCommercialReport(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] bool compare = true,
        [FromQuery] int? planId = null,
        [FromQuery] BillingCycle? billingCycle = null,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetCommercialReportQuery(preset, startDate, endDate, compare, planId, billingCycle), ct);
        return Ok(ApiResponse<CommercialReportDto>.SuccessResponse(result));
    }

    [HttpGet("commercial/table")]
    [Authorize(Policy = Permissions.Reports.ViewCommercial)]
    public async Task<IActionResult> GetCommercialTable(
        [FromQuery] ReportPeriodPreset preset = ReportPeriodPreset.Last30Days,
        [FromQuery] DateOnly? startDate = null,
        [FromQuery] DateOnly? endDate = null,
        [FromQuery] int? planId = null,
        [FromQuery] BillingCycle? billingCycle = null,
        [FromQuery] string? search = null,
        [FromQuery] int pageNumber = 1,
        [FromQuery] int pageSize = 10,
        CancellationToken ct = default)
    {
        var result = await sender.Send(
            new GetCommercialReportTableQuery(preset, startDate, endDate, planId, billingCycle, search, pageNumber, pageSize), ct);
        return Ok(ApiResponse<IReadOnlyList<CommercialReportRowDto>>.PagedSuccess(result.Items, result.PageNumber, result.PageSize, result.TotalCount));
    }
}
