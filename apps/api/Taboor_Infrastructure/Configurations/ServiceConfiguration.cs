using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class ServiceConfiguration : IEntityTypeConfiguration<Service>
{
    public void Configure(EntityTypeBuilder<Service> builder)
    {
        builder.ToTable("Services");

        builder.HasKey(s => s.Id);

        builder.Property(s => s.TenantId)
            .IsRequired();

        builder.Property(s => s.Name)
            .IsRequired()
            .HasMaxLength(120);

        builder.Property(s => s.Description)
            .HasMaxLength(500);

        builder.Property(s => s.TicketPrefix)
            .IsRequired()
            .HasMaxLength(4);

        builder.Property(s => s.EstimatedDurationMinutes)
            .IsRequired();

        builder.Property(s => s.Price)
            .HasPrecision(18, 2);

        builder.Property(s => s.IsActive)
            .HasDefaultValue(true);

        builder.Property(s => s.CreatedAt)
            .IsRequired();

        builder.HasAlternateKey(s => new { s.Id, s.TenantId });

        builder.HasOne(s => s.Tenant)
            .WithMany()
            .HasForeignKey(s => s.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Navigation(s => s.BranchServices)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(s => new { s.TenantId, s.Name })
            .IsUnique();

        builder.HasIndex(s => new { s.TenantId, s.TicketPrefix })
            .IsUnique();

        builder.HasIndex(s => new { s.TenantId, s.IsActive });
    }
}
