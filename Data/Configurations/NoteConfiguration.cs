using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class NoteConfiguration : IEntityTypeConfiguration<Note>
{
    public void Configure(EntityTypeBuilder<Note> builder)
    {
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Title).HasMaxLength(150).IsRequired();
        builder.Property(e => e.Content).IsRequired();
        builder.Property(e => e.UserId).HasMaxLength(450).IsRequired();
        builder.Property(e => e.AuthorName).HasMaxLength(256).IsRequired();
        builder.Property(e => e.Tags).HasMaxLength(250).IsRequired().HasDefaultValue(string.Empty);
        builder.Property(e => e.IsDeleted).IsRequired().HasDefaultValue(false);
        builder.Property(e => e.Visibility).IsRequired().HasDefaultValue(NoteVisibility.HalfPrivate).HasSentinel((NoteVisibility)(-1));

        // Performans ve Sıralama İndeksleri
        builder.HasIndex(e => new { e.IsDeleted, e.Visibility, e.IsPinned, e.CreatedAt })
            .HasDatabaseName("IX_Notes_IsDeleted_Visibility_IsPinned_CreatedAt");
        builder.HasIndex(e => e.CreatedAt)
            .HasDatabaseName("IX_Notes_CreatedAt");
        builder.HasIndex(e => e.UserId)
            .HasDatabaseName("IX_Notes_UserId");
    }
}
