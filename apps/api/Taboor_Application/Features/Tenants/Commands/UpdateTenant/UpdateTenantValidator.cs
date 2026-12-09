using FluentValidation;
using Taboor_Domain.Entities;

namespace Taboor_Application.Features.Tenants.Commands.UpdateTenant;

/// <summary>
/// Validator enforcing profile field constraints for UpdateTenantCommand.
/// </summary>
public class UpdateTenantValidator : AbstractValidator<UpdateTenantCommand>
{
    public UpdateTenantValidator()
    {
        RuleFor(x => x.Id)
            .NotEmpty().WithMessage("Tenant ID is required.");

        RuleFor(x => x.Name)
            .NotEmpty().WithMessage("Business name is required.")
            .MaximumLength(150).WithMessage("Business name cannot exceed 150 characters.");

        RuleFor(x => x.Category)
            .IsInEnum().WithMessage("Invalid business category.")
            .Must(c => c != BusinessCategory.Unspecified).WithMessage("Business category cannot be unspecified.")
            .When(x => x.Category.HasValue);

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
    }

    private static bool BeValidHttpUrl(string? url)
        => Uri.TryCreate(url, UriKind.Absolute, out var uri)
           && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private static bool BeValidLogoReference(string? url)
        => !string.IsNullOrWhiteSpace(url) &&
           (url.StartsWith("/uploads/logos/", StringComparison.OrdinalIgnoreCase) || BeValidHttpUrl(url));
}
