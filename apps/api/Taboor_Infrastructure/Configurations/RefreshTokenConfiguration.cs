using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Taboor_Domain.Entities;

namespace Taboor_Infrastructure.Configurations
{
    public class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
    {
        public void Configure(EntityTypeBuilder<RefreshToken> builder)
        {
            builder.Property(rt => rt.Token)
                .IsRequired()
                .HasMaxLength(128);

            builder.Property(rt => rt.UserId)
                .IsRequired()
                .HasMaxLength(450);

            builder.HasIndex(rt => rt.Token)
                .IsUnique();

            builder.HasOne(rt => rt.User)
                .WithMany()
                .HasForeignKey(rt => rt.UserId)
                .OnDelete(DeleteBehavior.Cascade);

            builder.Property(rt => rt.ClientType).HasMaxLength(32);
            builder.Property(rt => rt.DeviceName).HasMaxLength(150);
            builder.Property(rt => rt.OperatingSystem).HasMaxLength(100);
            builder.Property(rt => rt.Browser).HasMaxLength(100);
            builder.Property(rt => rt.IpAddress).HasMaxLength(64);
            builder.Property(rt => rt.RevokedByUserId).HasMaxLength(450);
            builder.Property(rt => rt.RevocationReason).HasMaxLength(200);

            builder.HasIndex(rt => rt.SessionId);
            builder.HasIndex(rt => new { rt.UserId, rt.IsRevoked });
        }
    }
}
