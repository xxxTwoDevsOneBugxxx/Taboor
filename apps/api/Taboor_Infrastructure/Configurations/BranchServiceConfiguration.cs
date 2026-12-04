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

        builder.Property(bs => bs.IsActive)
            .HasDefaultValue(true);

        builder.Property(bs => bs.AssignedAt)
            .IsRequired();

        builder.HasOne(bs => bs.Branch)
            .WithMany(b => b.BranchServices)
            .HasForeignKey(bs => bs.BranchId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(bs => bs.Service)
            .WithMany(s => s.BranchServices)
            .HasForeignKey(bs => bs.ServiceId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(bs => new { bs.BranchId, bs.IsActive });

        builder.HasIndex(bs => new { bs.ServiceId, bs.IsActive });
    }
}
