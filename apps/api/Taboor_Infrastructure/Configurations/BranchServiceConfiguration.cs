using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class BranchServiceConfiguration : IEntityTypeConfiguration<BranchService>
{
    public void Configure(EntityTypeBuilder<BranchService> builder)
    {
        builder.ToTable("BranchServices");

        builder.HasKey(bs => new { bs.BranchId, bs.ServiceId });

        builder.Property(bs => bs.TenantId)
            .IsRequired();

        builder.Property(bs => bs.IsActive)
            .HasDefaultValue(true);

        builder.Property(bs => bs.AssignedAt)
            .IsRequired();

        builder.HasOne(bs => bs.Branch)
            .WithMany(b => b.BranchServices)
            .HasForeignKey(bs => new { bs.BranchId, bs.TenantId })
            .HasPrincipalKey(b => new { b.Id, b.TenantId })
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(bs => bs.Service)
            .WithMany(s => s.BranchServices)
            .HasForeignKey(bs => new { bs.ServiceId, bs.TenantId })
            .HasPrincipalKey(s => new { s.Id, s.TenantId })
            .OnDelete(DeleteBehavior.NoAction);

        builder.HasIndex(bs => new { bs.BranchId, bs.IsActive });

        builder.HasIndex(bs => new { bs.ServiceId, bs.IsActive });

        builder.HasIndex(bs => new { bs.TenantId, bs.BranchId, bs.IsActive });
    }
}
