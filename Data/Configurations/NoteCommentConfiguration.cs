using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public sealed class NoteCommentConfiguration : IEntityTypeConfiguration<NoteComment>
{
    public void Configure(EntityTypeBuilder<NoteComment> builder)
    {
        builder.ToTable("NoteComments");
        builder.HasKey(c => c.Id);

        builder.Property(c => c.UserId).HasMaxLength(128);
        builder.Property(c => c.AuthorName).IsRequired().HasMaxLength(80);
        builder.Property(c => c.Content).IsRequired().HasMaxLength(1000);
        builder.Property(c => c.IpAddress).HasMaxLength(64);
        builder.Property(c => c.CreatedAtUtc).IsRequired();

        builder.HasIndex(c => new { c.NoteId, c.IsApproved });
        builder.HasIndex(c => new { c.ArticleNoteId, c.IsApproved });
        builder.HasIndex(c => c.CreatedAtUtc);

        builder.HasOne(c => c.Note)
            .WithMany(n => n.Comments)
            .HasForeignKey(c => c.NoteId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(c => c.ArticleNote)
            .WithMany(a => a.Comments)
            .HasForeignKey(c => c.ArticleNoteId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
