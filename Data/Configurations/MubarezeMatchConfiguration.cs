using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class MubarezeMatchConfiguration : IEntityTypeConfiguration<MubarezeMatch>
{
    public void Configure(EntityTypeBuilder<MubarezeMatch> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.MatchCode).HasMaxLength(32).IsRequired();
        builder.Property(e => e.ChallengerUserId).HasMaxLength(450).IsRequired();
        builder.Property(e => e.ChallengerUserName).HasMaxLength(64).IsRequired();
        builder.Property(e => e.OpponentUserId).HasMaxLength(450).IsRequired();
        builder.Property(e => e.OpponentUserName).HasMaxLength(64).IsRequired();
        builder.Property(e => e.GeographyMode).HasMaxLength(32).IsRequired();
        builder.Property(e => e.CurrentGeography).HasMaxLength(32).IsRequired();
        builder.Property(e => e.Status).HasMaxLength(24).IsRequired();
        builder.Property(e => e.CurrentTurnUserId).HasMaxLength(450).IsRequired();
        builder.Property(e => e.StateJson).IsRequired();
        builder.Property(e => e.WinnerUserId).HasMaxLength(450);
        builder.Property(e => e.WinnerUserName).HasMaxLength(64);
        builder.Property(e => e.DeletedBy).HasMaxLength(256);

        builder.HasIndex(e => e.MatchCode).IsUnique();
        builder.HasIndex(e => new { e.ChallengerUserId, e.Status, e.IsDeleted });
        builder.HasIndex(e => new { e.OpponentUserId, e.Status, e.IsDeleted });

        builder.HasMany(e => e.Moves)
            .WithOne(m => m.Match)
            .HasForeignKey(m => m.MatchId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

public class MubarezeMatchMoveConfiguration : IEntityTypeConfiguration<MubarezeMatchMove>
{
    public void Configure(EntityTypeBuilder<MubarezeMatchMove> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.ActorUserId).HasMaxLength(450).IsRequired();
        builder.Property(e => e.ActorUserName).HasMaxLength(64).IsRequired();
        builder.Property(e => e.MoveType).HasMaxLength(32).IsRequired();
        builder.Property(e => e.CardId).HasMaxLength(64);
        builder.Property(e => e.TargetRow).HasMaxLength(32);
        builder.Property(e => e.Summary).HasMaxLength(300);

        builder.HasIndex(e => new { e.MatchId, e.MoveNumber });
    }
}
