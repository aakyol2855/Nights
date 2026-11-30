using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class TasniflowUserProfileConfiguration : IEntityTypeConfiguration<TasniflowUserProfile>
{
    public void Configure(EntityTypeBuilder<TasniflowUserProfile> builder)
    {
        builder.ToTable("TasniflowUserProfiles");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.UserId).HasMaxLength(450).IsRequired();
        builder.Property(e => e.DisplayName).HasMaxLength(80).IsRequired().HasDefaultValue(string.Empty);
        builder.Property(e => e.ProfileImageFileName).HasMaxLength(120);
        builder.Property(e => e.ExternalAvatarUrl).HasMaxLength(2048);
        builder.Property(e => e.LastSelectedListKey).HasMaxLength(32).IsRequired().HasDefaultValue("all");
        builder.Property(e => e.UpdatedAtUtc).IsRequired();

        builder.HasIndex(e => e.UserId)
            .IsUnique()
            .HasDatabaseName("UX_TasniflowUserProfiles_UserId");
    }
}
