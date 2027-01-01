using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class PlanConfiguration : IEntityTypeConfiguration<Plan>
{
    public void Configure(EntityTypeBuilder<Plan> builder)
    {
        builder.ToTable("Plans");

        builder.HasKey(p => p.Id);

        builder.Property(p => p.Name)
            .IsRequired()
            .HasMaxLength(100);

        builder.HasIndex(p => p.Name)
            .IsUnique();

        builder.Property(p => p.Description)
            .HasMaxLength(500);

        builder.Property(p => p.MaxBranches);
        builder.Property(p => p.MaxStaff);
        builder.Property(p => p.MaxStaffPerBranch);
        builder.Property(p => p.MaxServices);
        builder.Property(p => p.MaxServicesPerBranch);
        builder.Property(p => p.MaxCounters);
        builder.Property(p => p.MaxCountersPerBranch);
        builder.Property(p => p.MaxMonthlyTickets);
        builder.Property(p => p.MaxMonthlyAppointments);

        builder.Property(p => p.IsActive)
            .HasDefaultValue(true);

        builder.Property(p => p.CreatedAt)
            .IsRequired();

        builder.Property(p => p.ConcurrencyStamp)
            .IsRequired()
            .HasMaxLength(64)
            .IsConcurrencyToken();

        builder.Navigation(p => p.Prices)
            .UsePropertyAccessMode(PropertyAccessMode.Field);
    }
}
