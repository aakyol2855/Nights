using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class TasniflowTaskConfiguration : IEntityTypeConfiguration<TasniflowTask>
{
    public void Configure(EntityTypeBuilder<TasniflowTask> builder)
    {
        builder.ToTable("TasniflowTasks");
        builder.HasKey(e => e.Id);

        builder.Property(e => e.UserId).HasMaxLength(450).IsRequired();
        builder.Property(e => e.Title).HasMaxLength(200).IsRequired();
        builder.Property(e => e.Content).HasMaxLength(2000).IsRequired().HasDefaultValue(string.Empty);
        builder.Property(e => e.IsImportant).IsRequired().HasDefaultValue(false);
        builder.Property(e => e.IsDaily).IsRequired().HasDefaultValue(false);
        builder.Property(e => e.DailyDurationMinutes).IsRequired().HasDefaultValue(0);
        builder.Property(e => e.GoalType).IsRequired().HasDefaultValue(TasniflowGoalType.None);
        builder.Property(e => e.CurrentValue).IsRequired().HasDefaultValue(0);
        builder.Property(e => e.UnitLabel).HasMaxLength(30);
        builder.Property(e => e.LastResetDateTr).HasColumnType("date");
        builder.Property(e => e.IsCompleted).IsRequired().HasDefaultValue(false);
        builder.Property(e => e.Status)
            .IsRequired()
            .HasDefaultValue(TasniflowTaskStatus.Pending)
            .HasSentinel((TasniflowTaskStatus)(-1));
        builder.Property(e => e.ElapsedTimeMs).IsRequired().HasDefaultValue(0L);
        builder.Property(e => e.DisplayOrder).IsRequired().HasDefaultValue(0L);
        builder.Property(e => e.CreatedAtUtc).IsRequired();

        builder.HasOne(e => e.List)
            .WithMany(l => l.Tasks)
            .HasForeignKey(e => e.ListId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(e => new { e.UserId, e.DisplayOrder })
            .HasDatabaseName("IX_TasniflowTasks_UserId_DisplayOrder");

        builder.HasIndex(e => new { e.UserId, e.ListId })
            .HasDatabaseName("IX_TasniflowTasks_UserId_ListId");

        builder.HasIndex(e => new { e.UserId, e.Status })
            .HasDatabaseName("IX_TasniflowTasks_UserId_Status");
    }
}
