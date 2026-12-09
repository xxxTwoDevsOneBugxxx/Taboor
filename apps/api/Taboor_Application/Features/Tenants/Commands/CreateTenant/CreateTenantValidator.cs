using FluentValidation;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.CreateTenant;

/// <summary>
/// Validator enforcing field and business constraints for CreateTenantCommand.
/// </summary>
public class CreateTenantValidator : AbstractValidator<CreateTenantCommand>
{
    public CreateTenantValidator()
    {
        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Business name is required.")
            .MaximumLength(150).WithMessage("Business name cannot exceed 150 characters.");

        RuleFor(x => x.Slug)
            .MaximumLength(100).WithMessage("Slug cannot exceed 100 characters.")
            .Matches("^[a-z0-9]+(?:-[a-z0-9]+)*$")
            .WithMessage("Slug must contain lowercase letters, numbers, and hyphens only (e.g., my-clinic).")
            .When(x => !string.IsNullOrWhiteSpace(x.Slug));

        RuleFor(x => x.Category)
            .IsInEnum().WithMessage("Invalid business category.")
            .Must(c => c != BusinessCategory.Unspecified).WithMessage("Business category is required.");

        RuleFor(x => x.ContactEmail)
            .NotEmpty().WithMessage("Contact email is required.")
            .EmailAddress().WithMessage("Invalid contact email format.")
            .MaximumLength(255).WithMessage("Contact email cannot exceed 255 characters.");

        RuleFor(x => x.ContactPhone)
            .NotEmpty().WithMessage("Contact phone is required.")
            .MaximumLength(20).WithMessage("Contact phone cannot exceed 20 characters.");

        RuleFor(x => x.LogoUrl)
            .MaximumLength(500).WithMessage("Logo URL cannot exceed 500 characters.")
            .Must(BeValidLogoReference).WithMessage("Logo URL must be a valid HTTP/HTTPS URL or uploaded logo path.")
            .When(x => !string.IsNullOrWhiteSpace(x.LogoUrl));

        RuleFor(x => x.Description)
            .MaximumLength(1000).WithMessage("Description cannot exceed 1000 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.Description));

        RuleFor(x => x.HeadquartersAddress)
            .MaximumLength(300).WithMessage("Headquarters address cannot exceed 300 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.HeadquartersAddress));

        RuleFor(x => x.WebsiteUrl)
            .MaximumLength(300).WithMessage("Website URL cannot exceed 300 characters.")
            .Must(BeValidHttpUrl).WithMessage("Website URL must be a valid HTTP or HTTPS URL.")
            .When(x => !string.IsNullOrWhiteSpace(x.WebsiteUrl));

        When(x => string.IsNullOrWhiteSpace(x.ExistingOwnerUserId), () =>
        {
            RuleFor(x => x.OwnerFullName)
                .NotEmpty().WithMessage("Owner full name is required.")
                .MaximumLength(150).WithMessage("Owner full name cannot exceed 150 characters.");

            RuleFor(x => x.OwnerEmail)
                .NotEmpty().WithMessage("Owner email is required.")
                .EmailAddress().WithMessage("Invalid owner email format.")
                .MaximumLength(255).WithMessage("Owner email cannot exceed 255 characters.");

            RuleFor(x => x.OwnerPhone)
                .NotEmpty().WithMessage("Owner phone is required.")
                .MaximumLength(20).WithMessage("Owner phone cannot exceed 20 characters.");
        });

        RuleFor(x => x.OwnerJobTitle)
            .MaximumLength(100).WithMessage("Job title cannot exceed 100 characters.")
            .When(x => !string.IsNullOrWhiteSpace(x.OwnerJobTitle));

        When(x => x.AssignSubscription && x.PlanId.HasValue, () =>
        {
            RuleFor(x => x.PlanId)
                .GreaterThan(0).WithMessage("A valid plan is required.");

            RuleFor(x => x.TrialDays)
                .InclusiveBetween(1, 365).WithMessage("Trial days must be between 1 and 365.")
                .When(x => x.IsTrial && x.TrialDays.HasValue);

            RuleFor(x => x.BillingCycle)
                .IsInEnum().WithMessage("Invalid billing cycle.")
                .When(x => !x.IsTrial && x.BillingCycle.HasValue);
        });
    }

    private static bool BeValidHttpUrl(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static bool BeValidLogoReference(string? url)
        => !string.IsNullOrWhiteSpace(url) &&
           (url.StartsWith("/uploads/logos/", StringComparison.OrdinalIgnoreCase) || BeValidHttpUrl(url));
}
