using FluentValidation;
using MediatR;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Security;
using Taboor_Domain.Entities.Settings;

namespace Taboor_Application.Features.Settings.Email;

// Queries
public sealed record GetEmailServiceStatusQuery : IRequest<EmailServiceStatusDto>;

public sealed class GetEmailServiceStatusQueryHandler(
    IEmailManagementService emailManagementService)
    : IRequestHandler<GetEmailServiceStatusQuery, EmailServiceStatusDto>
{
    public Task<EmailServiceStatusDto> Handle(GetEmailServiceStatusQuery request, CancellationToken ct)
        => emailManagementService.GetServiceStatusAsync(ct);
}

public sealed record GetEmailTemplatesCatalogQuery : IRequest<IReadOnlyList<EmailTemplateCatalogItemDto>>;

public sealed class GetEmailTemplatesCatalogQueryHandler(
    IEmailManagementService emailManagementService)
    : IRequestHandler<GetEmailTemplatesCatalogQuery, IReadOnlyList<EmailTemplateCatalogItemDto>>
{
    public Task<IReadOnlyList<EmailTemplateCatalogItemDto>> Handle(GetEmailTemplatesCatalogQuery request, CancellationToken ct)
        => emailManagementService.GetCatalogAsync(ct);
}

public sealed record GetEmailTemplateDetailQuery(string TemplateKey) : IRequest<EmailTemplateDetailDto>;

public sealed class GetEmailTemplateDetailQueryHandler(
    IEmailManagementService emailManagementService)
    : IRequestHandler<GetEmailTemplateDetailQuery, EmailTemplateDetailDto>
{
    public Task<EmailTemplateDetailDto> Handle(GetEmailTemplateDetailQuery request, CancellationToken ct)
        => emailManagementService.GetTemplateDetailAsync(request.TemplateKey, ct);
}

public sealed record GetEmailTemplateHistoryQuery(string TemplateKey)
    : IRequest<IReadOnlyList<EmailTemplateVersionSummaryDto>>;

public sealed class GetEmailTemplateHistoryQueryHandler(
    IEmailManagementService emailManagementService)
    : IRequestHandler<GetEmailTemplateHistoryQuery, IReadOnlyList<EmailTemplateVersionSummaryDto>>
{
    public Task<IReadOnlyList<EmailTemplateVersionSummaryDto>> Handle(GetEmailTemplateHistoryQuery request, CancellationToken ct)
        => emailManagementService.GetVersionHistoryAsync(request.TemplateKey, ct);
}

public sealed record GetEmailTemplateVersionDetailQuery(string TemplateKey, Guid VersionId)
    : IRequest<EmailTemplateVersionDetailDto>;

public sealed class GetEmailTemplateVersionDetailQueryHandler(
    IEmailManagementService emailManagementService)
    : IRequestHandler<GetEmailTemplateVersionDetailQuery, EmailTemplateVersionDetailDto>
{
    public Task<EmailTemplateVersionDetailDto> Handle(GetEmailTemplateVersionDetailQuery request, CancellationToken ct)
        => emailManagementService.GetVersionDetailAsync(request.TemplateKey, request.VersionId, ct);
}

public sealed record GetEmailDeliveryLogsQuery(
    string? TemplateKey,
    string? Language,
    EmailDeliveryStatus? Status,
    bool? IsTest,
    bool? UsedFallback,
    DateTime? FromUtc,
    DateTime? ToUtc,
    string? Search,
    int PageNumber = 1,
    int PageSize = 20) : IRequest<EmailDeliveryLogsPageDto>;

public sealed class GetEmailDeliveryLogsQueryHandler(
    IEmailManagementService emailManagementService,
    ICurrentUserService currentUserService,
    IPlatformPermissionService permissionService)
    : IRequestHandler<GetEmailDeliveryLogsQuery, EmailDeliveryLogsPageDto>
{
    public async Task<EmailDeliveryLogsPageDto> Handle(GetEmailDeliveryLogsQuery request, CancellationToken ct)
    {
        var canViewRecipient = !string.IsNullOrWhiteSpace(currentUserService.UserId) &&
            await permissionService.HasPermissionAsync(
                currentUserService.UserId,
                Permissions.Settings.Email.ViewRecipientDetails,
                ct);
        return await emailManagementService.GetDeliveryLogsAsync(
            request.TemplateKey,
            request.Language,
            request.Status,
            request.IsTest,
            request.UsedFallback,
            request.FromUtc,
            request.ToUtc,
            request.Search,
            request.PageNumber,
            request.PageSize,
            canViewRecipient,
            ct);
    }
}

// Commands
public sealed record TestEmailConnectionCommand : IRequest<EmailConnectionTestResultDto>;

public sealed class TestEmailConnectionCommandHandler(
    IEmailManagementService emailManagementService,
    ICurrentUserService currentUserService)
    : IRequestHandler<TestEmailConnectionCommand, EmailConnectionTestResultDto>
{
    public Task<EmailConnectionTestResultDto> Handle(TestEmailConnectionCommand request, CancellationToken ct)
        => emailManagementService.TestConnectionAsync(
            currentUserService.UserId,
            null,
            ct);
}

public sealed record SaveEmailTemplateDraftCommand(
    string TemplateKey,
    string? SubjectEn,
    string? HtmlEn,
    string? VisualBlocksEnJson,
    string? SubjectAr,
    string? HtmlAr,
    string? VisualBlocksArJson,
    string? ExpectedConcurrencyStamp) : IRequest<EmailTemplateDetailDto>;

public sealed class SaveEmailTemplateDraftValidator : AbstractValidator<SaveEmailTemplateDraftCommand>
{
    public SaveEmailTemplateDraftValidator()
    {
        RuleFor(x => x.TemplateKey).NotEmpty().MaximumLength(100);
        RuleFor(x => x.SubjectEn).MaximumLength(200);
        RuleFor(x => x.SubjectAr).MaximumLength(200);
    }
}

public sealed class SaveEmailTemplateDraftCommandHandler(
    IEmailManagementService emailManagementService,
    ICurrentUserService currentUserService)
    : IRequestHandler<SaveEmailTemplateDraftCommand, EmailTemplateDetailDto>
{
    public Task<EmailTemplateDetailDto> Handle(SaveEmailTemplateDraftCommand request, CancellationToken ct)
        => emailManagementService.SaveDraftAsync(
            request.TemplateKey,
            request.SubjectEn,
            request.HtmlEn,
            request.VisualBlocksEnJson,
            request.SubjectAr,
            request.HtmlAr,
            request.VisualBlocksArJson,
            request.ExpectedConcurrencyStamp,
            currentUserService.UserId,
            null,
            ct);
}

public sealed record PublishEmailTemplateCommand(
    string TemplateKey,
    string? ExpectedDraftConcurrencyStamp,
    string? PublicationNote) : IRequest<EmailTemplateDetailDto>;

public sealed class PublishEmailTemplateValidator : AbstractValidator<PublishEmailTemplateCommand>
{
    public PublishEmailTemplateValidator()
    {
        RuleFor(x => x.TemplateKey).NotEmpty().MaximumLength(100);
        RuleFor(x => x.ExpectedDraftConcurrencyStamp).NotEmpty();
        RuleFor(x => x.PublicationNote).MaximumLength(500);
    }
}

public sealed class PublishEmailTemplateCommandHandler(
    IEmailManagementService emailManagementService,
    ICurrentUserService currentUserService)
    : IRequestHandler<PublishEmailTemplateCommand, EmailTemplateDetailDto>
{
    public Task<EmailTemplateDetailDto> Handle(PublishEmailTemplateCommand request, CancellationToken ct)
        => emailManagementService.PublishTemplateAsync(
            request.TemplateKey,
            request.ExpectedDraftConcurrencyStamp,
            request.PublicationNote,
            currentUserService.UserId,
            null,
            ct);
}

public sealed record RestoreEmailTemplateVersionCommand(
    string TemplateKey,
    Guid VersionId,
    string? ExpectedDraftConcurrencyStamp) : IRequest<EmailTemplateDetailDto>;

public sealed class RestoreEmailTemplateVersionCommandHandler(
    IEmailManagementService emailManagementService,
    ICurrentUserService currentUserService)
    : IRequestHandler<RestoreEmailTemplateVersionCommand, EmailTemplateDetailDto>
{
    public Task<EmailTemplateDetailDto> Handle(RestoreEmailTemplateVersionCommand request, CancellationToken ct)
        => emailManagementService.RestoreVersionToDraftAsync(
            request.TemplateKey,
            request.VersionId,
            request.ExpectedDraftConcurrencyStamp,
            currentUserService.UserId,
            null,
            ct);
}

public sealed record RestoreEmailTemplateDefaultToDraftCommand(
    string TemplateKey,
    string? ExpectedDraftConcurrencyStamp) : IRequest<EmailTemplateDetailDto>;

public sealed class RestoreEmailTemplateDefaultToDraftCommandHandler(
    IEmailManagementService emailManagementService,
    ICurrentUserService currentUserService)
    : IRequestHandler<RestoreEmailTemplateDefaultToDraftCommand, EmailTemplateDetailDto>
{
    public Task<EmailTemplateDetailDto> Handle(RestoreEmailTemplateDefaultToDraftCommand request, CancellationToken ct)
        => emailManagementService.RestoreDefaultToDraftAsync(
            request.TemplateKey,
            request.ExpectedDraftConcurrencyStamp,
            currentUserService.UserId,
            null,
            ct);
}

public sealed record ActivateEmailTemplateBundledDefaultCommand(
    string TemplateKey,
    string? ExpectedTemplateConcurrencyStamp,
    string? Reason) : IRequest<EmailTemplateDetailDto>;

public sealed class ActivateEmailTemplateBundledDefaultCommandHandler(
    IEmailManagementService emailManagementService,
    ICurrentUserService currentUserService)
    : IRequestHandler<ActivateEmailTemplateBundledDefaultCommand, EmailTemplateDetailDto>
{
    public Task<EmailTemplateDetailDto> Handle(ActivateEmailTemplateBundledDefaultCommand request, CancellationToken ct)
        => emailManagementService.ActivateBundledDefaultAsync(
            request.TemplateKey,
            request.ExpectedTemplateConcurrencyStamp,
            request.Reason,
            currentUserService.UserId,
            null,
            ct);
}

public sealed record PreviewEmailTemplateCommand(
    string TemplateKey,
    string Language,
    string SourceMode,
    string? DraftSubject,
    string? DraftHtml) : IRequest<EmailTemplatePreviewDto>;

public sealed class PreviewEmailTemplateCommandHandler(
    IEmailManagementService emailManagementService)
    : IRequestHandler<PreviewEmailTemplateCommand, EmailTemplatePreviewDto>
{
    public Task<EmailTemplatePreviewDto> Handle(PreviewEmailTemplateCommand request, CancellationToken ct)
        => emailManagementService.PreviewTemplateAsync(
            request.TemplateKey,
            request.Language,
            request.SourceMode,
            request.DraftSubject,
            request.DraftHtml,
            ct);
}

public sealed record SendTestEmailCommand(
    string TemplateKey,
    string RecipientEmail,
    string Language,
    string SourceMode,
    string? DraftSubject,
    string? DraftHtml) : IRequest<EmailDeliveryLogItemDto>;

public sealed class SendTestEmailValidator : AbstractValidator<SendTestEmailCommand>
{
    public SendTestEmailValidator()
    {
        RuleFor(x => x.TemplateKey).NotEmpty().MaximumLength(100);
        RuleFor(x => x.RecipientEmail).NotEmpty().EmailAddress().MaximumLength(256);
        RuleFor(x => x.Language).NotEmpty().Must(l => l is "en" or "ar");
        RuleFor(x => x.SourceMode).NotEmpty().Must(m => m is "draft" or "published" or "default");
    }
}

public sealed class SendTestEmailCommandHandler(
    IEmailManagementService emailManagementService,
    ICurrentUserService currentUserService)
    : IRequestHandler<SendTestEmailCommand, EmailDeliveryLogItemDto>
{
    public Task<EmailDeliveryLogItemDto> Handle(SendTestEmailCommand request, CancellationToken ct)
        => emailManagementService.SendTestEmailAsync(
            request.TemplateKey,
            request.RecipientEmail,
            request.Language,
            request.SourceMode,
            request.DraftSubject,
            request.DraftHtml,
            currentUserService.UserId,
            null,
            ct);
}
