using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class BranchWorkingHourConfiguration : IEntityTypeConfiguration<BranchWorkingHour>
{
    public void Configure(EntityTypeBuilder<BranchWorkingHour> builder)
    {
        builder.ToTable("BranchWorkingHours");

        builder.HasKey(h => h.Id);

        builder.Property(h => h.BranchId)
            .IsRequired();

        builder.Property(h => h.DayOfWeek)
            .IsRequired();

        builder.Property(h => h.IsOpen)
            .IsRequired();

        builder.HasIndex(h => new { h.BranchId, h.DayOfWeek })
            .IsUnique();
    }
}
