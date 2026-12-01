using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class MemoryCommentConfiguration : IEntityTypeConfiguration<MemoryComment>
{
    public void Configure(EntityTypeBuilder<MemoryComment> builder)
    {
        builder.HasKey(c => c.Id);

        builder.Property(c => c.UserId)
            .HasMaxLength(450)
            .IsRequired();

        builder.Property(c => c.AuthorName)
            .HasMaxLength(120)
            .IsRequired();

        builder.Property(c => c.Content)
            .HasMaxLength(500)
            .IsRequired();

        builder.Property(c => c.DeletedBy)
            .HasMaxLength(150);

        builder.HasOne(c => c.Memory)
            .WithMany(m => m.Comments)
            .HasForeignKey(c => c.MemoryId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(c => c.MemoryId);
        builder.HasIndex(c => c.CreatedAtUtc);
    }
}
