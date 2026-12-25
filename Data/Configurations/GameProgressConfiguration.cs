using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class GameProgressConfiguration : IEntityTypeConfiguration<GameProgress>
{
    public void Configure(EntityTypeBuilder<GameProgress> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.Property(x => x.GameSlug).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Data).IsRequired();
        builder.Property(x => x.Revision).IsConcurrencyToken();
        builder.HasIndex(x => new { x.UserId, x.GameSlug }).IsUnique();
    }
}
