using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class ArticleHelpfulVoteConfiguration : IEntityTypeConfiguration<ArticleHelpfulVote>
{
    public void Configure(EntityTypeBuilder<ArticleHelpfulVote> builder)
    {
        builder.Property(x => x.UserId).HasMaxLength(450);
        builder.Property(x => x.VoterKey).HasMaxLength(64).IsRequired();
        builder.HasIndex(x => new { x.ArticleNoteId, x.VoterKey }).IsUnique();
        builder.HasIndex(x => x.UserId);
        builder.HasOne(x => x.ArticleNote).WithMany().HasForeignKey(x => x.ArticleNoteId).OnDelete(DeleteBehavior.Cascade);
    }
}
