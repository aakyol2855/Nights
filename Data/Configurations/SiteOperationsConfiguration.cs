using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class DailyPageViewConfiguration : IEntityTypeConfiguration<DailyPageView>
{
    public void Configure(EntityTypeBuilder<DailyPageView> builder)
    {
        builder.Property(x => x.Path).HasMaxLength(200).IsRequired();
        builder.HasIndex(x => new { x.Day, x.Path }).IsUnique();
    }
}

public class ContactMessageConfiguration : IEntityTypeConfiguration<ContactMessage>
{
    public void Configure(EntityTypeBuilder<ContactMessage> builder)
    {
        builder.Property(x => x.Name).HasMaxLength(80).IsRequired();
        builder.Property(x => x.Email).HasMaxLength(256).IsRequired();
        builder.Property(x => x.Subject).HasMaxLength(120).IsRequired();
        builder.Property(x => x.Body).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.UserId).HasMaxLength(450);
        builder.HasIndex(x => new { x.IsArchived, x.CreatedAtUtc });
    }
}
