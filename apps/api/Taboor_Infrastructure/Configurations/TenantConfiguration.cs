using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class TenantConfiguration : IEntityTypeConfiguration<Tenant>
{
    public void Configure(EntityTypeBuilder<Tenant> builder)
    {
        builder.ToTable("Tenants");

        builder.HasKey(t => t.Id);

        builder.Property(t => t.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(t => t.Slug)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(t => t.Slug)
            .IsUnique();

        builder.Property(t => t.ContactEmail)
            .IsRequired()
            .HasMaxLength(255);

        builder.Property(t => t.ContactPhone)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(t => t.LogoUrl)
            .HasMaxLength(500);

        builder.Property(t => t.Category)
            .HasConversion<string>()
            .HasMaxLength(40)
            .IsRequired()
            .HasDefaultValue(BusinessCategory.Unspecified);

        builder.Property(t => t.Description)
            .HasMaxLength(1000);

        builder.Property(t => t.HeadquartersAddress)
            .HasMaxLength(300);

        builder.Property(t => t.WebsiteUrl)
            .HasMaxLength(300);

        builder.Property(t => t.CountryCode)
            .IsRequired()
            .HasMaxLength(2)
            .HasDefaultValue("EG");

        builder.Property(t => t.DefaultLanguage)
            .IsRequired()
            .HasMaxLength(10)
            .HasDefaultValue("ar");

        builder.Property(t => t.TimeZone)
            .IsRequired()
            .HasMaxLength(64)
            .HasDefaultValue("Africa/Cairo");

        builder.Property(t => t.Currency)
            .IsRequired()
            .HasMaxLength(3)
            .HasDefaultValue("EGP");

        builder.Property(t => t.CreationSource)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired()
            .HasDefaultValue(TenantCreationSource.Unknown);

        builder.Property(t => t.Status)
            .HasConversion<string>()
            .HasMaxLength(30)
            .IsRequired();

        builder.Property(t => t.SuspendedByUserId)
            .HasMaxLength(450);

        builder.Property(t => t.SuspensionReason)
            .HasMaxLength(500);

        builder.Property(t => t.IsDeleted)
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(t => t.DeletedByUserId)
            .HasMaxLength(450);

        builder.Property(t => t.PreviousStatusBeforeDelete)
            .HasConversion<string>()
            .HasMaxLength(30);

        builder.Property(t => t.DeletionReason)
            .HasMaxLength(500);

        builder.Property(t => t.ConcurrencyStamp)
            .IsRequired()
            .HasMaxLength(64)
            .IsConcurrencyToken();

        builder.Property(t => t.CreatedAt)
            .IsRequired();

        builder.HasIndex(t => new { t.IsDeleted, t.Status });
        builder.HasIndex(t => new { t.IsDeleted, t.Category });
    }
}
