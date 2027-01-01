using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations;

public class UserPasswordHistoryConfiguration : IEntityTypeConfiguration<UserPasswordHistory>
{
    public void Configure(EntityTypeBuilder<UserPasswordHistory> builder)
    {
        builder.ToTable("UserPasswordHistories");
        builder.HasKey(h => h.Id);

        builder.Property(h => h.UserId)
            .IsRequired()
            .HasMaxLength(450);

        builder.Property(h => h.PasswordHash)
            .IsRequired()
            .HasMaxLength(512);

        builder.Property(h => h.CreatedAtUtc)
            .IsRequired();

        builder.HasIndex(h => new { h.UserId, h.CreatedAtUtc });

        builder.HasOne(h => h.User)
            .WithMany()
            .HasForeignKey(h => h.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
