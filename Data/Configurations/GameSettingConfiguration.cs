using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class GameSettingConfiguration : IEntityTypeConfiguration<GameSetting>
{
    public void Configure(EntityTypeBuilder<GameSetting> builder)
    {
        builder.HasKey(e => e.Id);

        builder.Property(e => e.GameSlug)
            .HasMaxLength(64)
            .IsRequired();

        builder.Property(e => e.DifficultyMultipliersJson)
            .HasMaxLength(2000)
            .IsRequired();

        builder.HasIndex(e => e.GameSlug)
            .IsUnique();
    }
}
