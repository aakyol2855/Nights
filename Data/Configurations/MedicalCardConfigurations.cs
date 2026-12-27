using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class MedicalCardPackConfiguration : IEntityTypeConfiguration<MedicalCardPack>
{
    public void Configure(EntityTypeBuilder<MedicalCardPack> builder)
    {
        builder.Property(x => x.Key).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(120).IsRequired();
        builder.HasIndex(x => x.Key).IsUnique();
    }
}

public class MedicalCardConfiguration : IEntityTypeConfiguration<MedicalCard>
{
    public void Configure(EntityTypeBuilder<MedicalCard> builder)
    {
        builder.Property(x => x.Key).HasMaxLength(16).IsUnicode(false).IsRequired();
        builder.Property(x => x.Subject).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Topic).HasMaxLength(80).IsRequired();
        builder.Property(x => x.ClassYears).HasMaxLength(6).IsUnicode(false).IsRequired();
        builder.Property(x => x.Front).HasMaxLength(200).IsRequired();
        builder.Property(x => x.FrontNormalized).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Answer).HasMaxLength(300).IsRequired();
        builder.Property(x => x.Info).HasMaxLength(1000).IsRequired();
        builder.Property(x => x.Detail).HasMaxLength(3000).IsRequired();
        builder.Property(x => x.SourcesJson).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.ImageHash).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.ImageAuthor).HasMaxLength(300);
        builder.Property(x => x.ImageLicence).HasMaxLength(100);
        builder.Property(x => x.ImagePage).HasMaxLength(800);
        builder.Property(x => x.ContentHash).HasMaxLength(16).IsUnicode(false).IsRequired();

        builder.HasOne(x => x.Pack).WithMany(p => p.Cards).HasForeignKey(x => x.PackId).OnDelete(DeleteBehavior.Cascade);
        builder.HasIndex(x => x.Key).IsUnique();
        builder.HasIndex(x => x.ImageHash);
    }
}

public class MedicalCardProgressConfiguration : IEntityTypeConfiguration<MedicalCardProgress>
{
    public void Configure(EntityTypeBuilder<MedicalCardProgress> builder)
    {
        builder.HasKey(x => new { x.UserId, x.CardKey });
        builder.Property(x => x.UserId).HasMaxLength(450);
        builder.Property(x => x.CardKey).HasMaxLength(16).IsUnicode(false);
    }
}

public class MedicalCardReportConfiguration : IEntityTypeConfiguration<MedicalCardReport>
{
    public void Configure(EntityTypeBuilder<MedicalCardReport> builder)
    {
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.Property(x => x.CardKey).HasMaxLength(16).IsUnicode(false).IsRequired();
        builder.Property(x => x.Text).HasMaxLength(500);
        builder.HasIndex(x => new { x.UserId, x.CardKey });
        builder.HasIndex(x => x.ResolvedAtUtc);
    }
}
