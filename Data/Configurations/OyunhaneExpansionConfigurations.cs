using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.Property(x => x.AvatarKey).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Bio).HasMaxLength(300);
        builder.HasIndex(x => x.UserId).IsUnique();
    }
}

public class UserAchievementConfiguration : IEntityTypeConfiguration<UserAchievement>
{
    public void Configure(EntityTypeBuilder<UserAchievement> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.Property(x => x.BadgeKey).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(100).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(240).IsRequired();
        builder.Property(x => x.Icon).HasMaxLength(16).IsRequired();
        builder.HasIndex(x => new { x.UserId, x.BadgeKey }).IsUnique();
    }
}

public class DailySudokuAttemptConfiguration : IEntityTypeConfiguration<DailySudokuAttempt>
{
    public void Configure(EntityTypeBuilder<DailySudokuAttempt> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.Property(x => x.Difficulty).HasMaxLength(20).IsRequired();
        builder.HasIndex(x => new { x.UserId, x.PuzzleDate }).IsUnique();
    }
}

public class GameRoomStatConfiguration : IEntityTypeConfiguration<GameRoomStat>
{
    public void Configure(EntityTypeBuilder<GameRoomStat> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.Property(x => x.GameSlug).HasMaxLength(40).IsRequired();
        builder.HasIndex(x => new { x.UserId, x.GameSlug });
    }
}

public class TabooCardConfiguration : IEntityTypeConfiguration<TabooCard>
{
    public void Configure(EntityTypeBuilder<TabooCard> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Word).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Forbidden1).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Forbidden2).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Forbidden3).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Forbidden4).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Forbidden5).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(50).IsRequired();
        builder.HasIndex(x => x.Word).IsUnique();
    }
}
