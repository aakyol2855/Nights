using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class SeasonBadgeConfiguration : IEntityTypeConfiguration<SeasonBadge>
{
    public void Configure(EntityTypeBuilder<SeasonBadge> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.SeasonKey).HasMaxLength(20).IsRequired();
        builder.Property(e => e.PeriodType).HasMaxLength(16).IsRequired();
        builder.Property(e => e.GameSlug).HasMaxLength(50).IsRequired();
        builder.Property(e => e.BadgeTitle).HasMaxLength(80).IsRequired();
        builder.Property(e => e.BadgeIcon).HasMaxLength(16).IsRequired();
        builder.Property(e => e.UserId).HasMaxLength(450);
        builder.Property(e => e.PlayerDisplayName).HasMaxLength(64).IsRequired();
        builder.Property(e => e.AwardedBy).HasMaxLength(120);
        builder.Property(e => e.IsDeleted).IsRequired().HasDefaultValue(false);

        builder.HasIndex(e => new { e.SeasonKey, e.GameSlug, e.IsDeleted })
            .HasDatabaseName("IX_SeasonBadges_Season_Game_IsDeleted");

        builder.HasIndex(e => new { e.PlayerDisplayName, e.IsDeleted })
            .HasDatabaseName("IX_SeasonBadges_Player_IsDeleted");
    }
}
