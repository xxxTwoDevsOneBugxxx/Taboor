using MediatR;
using Microsoft.EntityFrameworkCore;
using Taboor_Application.Common.Models;
using Taboor_Application.Common.Exceptions;
using Taboor_Application.Common.Interfaces;
using Taboor_Application.Common.Interfaces.Billing;
using Taboor_Application.Features.Billing.CreditNotes.DTOs;
using Taboor_Domain.Entities.Billing;

namespace Taboor_Application.Features.Billing.CreditNotes.Queries;

public sealed record GetBillingCreditNotesQuery(
    int PageNumber = 1,
    int PageSize = 20,
    Guid? TenantId = null,
    Guid? InvoiceId = null,
    BillingEnvironment? Environment = null,
    string? Currency = null,
    string? Search = null,
    DateTime? FromUtc = null,
    DateTime? ToUtc = null) : IRequest<PagedResult<BillingCreditNoteDto>>;

public sealed class GetBillingCreditNotesQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingCreditNotesQuery, PagedResult<BillingCreditNoteDto>>
{
    public async Task<PagedResult<BillingCreditNoteDto>> Handle(GetBillingCreditNotesQuery request, CancellationToken ct)
    {
        var pageNumber = Math.Max(1, request.PageNumber);
        var pageSize = Math.Clamp(request.PageSize, 1, 100);

        var query = context.BillingCreditNotes.AsNoTracking();

        if (request.TenantId.HasValue)
            query = query.Where(c => c.TenantId == request.TenantId.Value);
        if (request.InvoiceId.HasValue)
            query = query.Where(c => c.InvoiceId == request.InvoiceId.Value);
        if (request.Environment.HasValue)
            query = query.Where(c => c.Environment == request.Environment.Value);
        if (!string.IsNullOrWhiteSpace(request.Currency))
        {
            var cur = request.Currency.Trim().ToUpperInvariant();
            query = query.Where(c => c.Currency == cur);
        }
        if (request.FromUtc.HasValue)
            query = query.Where(c => c.IssuedAtUtc >= request.FromUtc.Value);
        if (request.ToUtc.HasValue)
            query = query.Where(c => c.IssuedAtUtc <= request.ToUtc.Value);
        if (!string.IsNullOrWhiteSpace(request.Search))
        {
            var term = request.Search.Trim();
            query = query.Where(c =>
                c.CreditNoteNumber.Contains(term)
                || (c.OriginalInvoiceNumberSnapshot != null && c.OriginalInvoiceNumberSnapshot.Contains(term))
                || (c.TenantNameSnapshot != null && c.TenantNameSnapshot.Contains(term)));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderByDescending(c => c.IssuedAtUtc)
            .Skip((pageNumber - 1) * pageSize)
            .Take(pageSize)
            .Select(c => new BillingCreditNoteDto(
                c.Id,
                c.TenantId,
                c.InvoiceId,
                c.RefundId,
                c.CreditNoteNumber,
                c.OriginalInvoiceNumberSnapshot ?? c.Invoice.InvoiceNumber,
                c.Environment,
                c.Currency,
                c.Amount,
                c.Reason,
                c.IssuedAtUtc,
                c.IssuedByUserId,
                c.TenantNameSnapshot,
                c.IssuerNameEnSnapshot,
                c.IssuerNameArSnapshot))
            .ToListAsync(ct);

        return new PagedResult<BillingCreditNoteDto>(items, totalCount, pageNumber, pageSize);
    }
}

public sealed record GetBillingCreditNoteByIdQuery(Guid CreditNoteId) : IRequest<BillingCreditNoteDto>;

public sealed class GetBillingCreditNoteByIdQueryHandler(IApplicationDbContext context)
    : IRequestHandler<GetBillingCreditNoteByIdQuery, BillingCreditNoteDto>
{
    public async Task<BillingCreditNoteDto> Handle(GetBillingCreditNoteByIdQuery request, CancellationToken ct)
    {
        return await context.BillingCreditNotes
            .AsNoTracking()
            .Where(c => c.Id == request.CreditNoteId)
            .Select(c => new BillingCreditNoteDto(
                c.Id,
                c.TenantId,
                c.InvoiceId,
                c.RefundId,
                c.CreditNoteNumber,
                c.OriginalInvoiceNumberSnapshot ?? c.Invoice.InvoiceNumber,
                c.Environment,
                c.Currency,
                c.Amount,
                c.Reason,
                c.IssuedAtUtc,
                c.IssuedByUserId,
                c.TenantNameSnapshot,
                c.IssuerNameEnSnapshot,
                c.IssuerNameArSnapshot))
            .FirstOrDefaultAsync(ct)
            ?? throw AppException.NotFound("Credit note was not found.");
    }
}

public sealed record DownloadBillingCreditNotePdfQuery(
    Guid CreditNoteId,
    BillingPdfLanguage Language = BillingPdfLanguage.English) : IRequest<GeneratedBillingPdf>;

public sealed class DownloadBillingCreditNotePdfQueryHandler(
    IApplicationDbContext context,
    IBillingDocumentPdfGenerator pdfGenerator)
    : IRequestHandler<DownloadBillingCreditNotePdfQuery, GeneratedBillingPdf>
{
    public async Task<GeneratedBillingPdf> Handle(DownloadBillingCreditNotePdfQuery request, CancellationToken ct)
    {
        var creditNote = await context.BillingCreditNotes
            .AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == request.CreditNoteId, ct)
            ?? throw AppException.NotFound("Credit note was not found.");

        var invoice = await context.BillingInvoices
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == creditNote.InvoiceId, ct)
            ?? throw AppException.NotFound("Associated invoice was not found.");

        return await pdfGenerator.GenerateCreditNotePdfAsync(creditNote, invoice, request.Language, ct);
    }
}
