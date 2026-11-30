using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class TasniflowListConfiguration : IEntityTypeConfiguration<TasniflowList>
{
    public void Configure(EntityTypeBuilder<TasniflowList> builder)
    {
        builder.ToTable("TasniflowLists");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.UserId).HasMaxLength(450).IsRequired();
        builder.Property(e => e.Name).HasMaxLength(50).IsRequired();
        builder.Property(e => e.DisplayOrder).IsRequired().HasDefaultValue(0L);
        builder.Property(e => e.CreatedAtUtc).IsRequired();

        builder.HasIndex(e => new { e.UserId, e.DisplayOrder })
            .HasDatabaseName("IX_TasniflowLists_UserId_DisplayOrder");

        builder.HasIndex(e => new { e.UserId, e.Name })
            .HasDatabaseName("IX_TasniflowLists_UserId_Name");
    }
}
