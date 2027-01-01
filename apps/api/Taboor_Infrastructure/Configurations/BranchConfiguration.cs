using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class BranchConfiguration : IEntityTypeConfiguration<Branch>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.ToTable("Branches");

        builder.HasKey(b => b.Id);

        builder.Property(b => b.TenantId)
            .IsRequired();

        builder.Property(b => b.Name)
            .IsRequired()
            .HasMaxLength(150);

        builder.Property(b => b.Address)
            .IsRequired()
            .HasMaxLength(300);

        builder.Property(b => b.City)
            .HasMaxLength(100);

        builder.Property(b => b.Phone)
            .IsRequired()
            .HasMaxLength(20);

        builder.Property(b => b.GoogleMapsUrl)
            .HasMaxLength(500);

        builder.Property(b => b.IsActive)
            .HasDefaultValue(true);

        builder.Property(b => b.CreatedAt)
            .IsRequired();

        builder.HasAlternateKey(b => new { b.Id, b.TenantId });

        builder.HasOne(b => b.Tenant)
            .WithMany()
            .HasForeignKey(b => b.TenantId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasMany(b => b.WorkingHours)
            .WithOne(h => h.Branch)
            .HasForeignKey(h => h.BranchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.Navigation(b => b.WorkingHours)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.Navigation(b => b.BranchServices)
            .UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(b => new { b.TenantId, b.Name })
            .IsUnique();

        builder.HasIndex(b => new { b.TenantId, b.IsActive });

        builder.HasIndex(b => new { b.Latitude, b.Longitude });
    }
}
