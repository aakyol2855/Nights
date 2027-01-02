using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Nights.Infrastructure;
using Nights.Models.Entities;

namespace Nights.Data.Configurations;

public class LanguageConfiguration : IEntityTypeConfiguration<Language>
{
    public void Configure(EntityTypeBuilder<Language> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Code).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Name).HasMaxLength(60).IsRequired();
        builder.Property(x => x.FlagIcon).HasMaxLength(16).IsRequired();
        builder.HasIndex(x => x.Code).IsUnique();
    }
}

public class FlashcardConfiguration : IEntityTypeConfiguration<Flashcard>
{
    public void Configure(EntityTypeBuilder<Flashcard> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Category).HasMaxLength(80).IsRequired();
        builder.Property(x => x.FrontWordOrPhrase).HasMaxLength(200).IsRequired();
        builder.Property(x => x.BackMeaning).HasMaxLength(300).IsRequired();
        builder.Property(x => x.ExampleSentence).HasMaxLength(400);
        builder.Property(x => x.PronunciationHint).HasMaxLength(150);
        builder.Property(x => x.ExampleTranslation).HasMaxLength(400);
        builder.Property(x => x.Key).HasMaxLength(16).IsUnicode(false);
        builder.Property(x => x.ContentHash).HasMaxLength(16).IsUnicode(false);
        builder.HasIndex(x => x.Key).IsUnique();
        builder.HasIndex(x => new { x.LanguageId, x.DifficultyLevel });
        builder.HasOne(x => x.Pack).WithMany(p => p.Cards).HasForeignKey(x => x.PackId).OnDelete(DeleteBehavior.Cascade);

        builder.HasOne(x => x.Language)
            .WithMany(l => l.Flashcards)
            .HasForeignKey(x => x.LanguageId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.LanguageId, x.Category });
    }
}

public class FlashcardPackConfiguration : IEntityTypeConfiguration<FlashcardPack>
{
    public void Configure(EntityTypeBuilder<FlashcardPack> builder)
    {
        builder.Property(x => x.Key).HasMaxLength(60).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(120).IsRequired();
        builder.HasIndex(x => x.Key).IsUnique();
    }
}

public class UserLanguageLevelConfiguration : IEntityTypeConfiguration<UserLanguageLevel>
{
    public void Configure(EntityTypeBuilder<UserLanguageLevel> builder)
    {
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.HasIndex(x => new { x.UserId, x.LanguageId }).IsUnique();
    }
}

public class UserLanguageTestConfiguration : IEntityTypeConfiguration<UserLanguageTest>
{
    public void Configure(EntityTypeBuilder<UserLanguageTest> builder)
    {
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.HasIndex(x => new { x.UserId, x.LanguageId });
    }
}

public class UserFlashcardProgressConfiguration : IEntityTypeConfiguration<UserFlashcardProgress>
{
    public void Configure(EntityTypeBuilder<UserFlashcardProgress> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).HasMaxLength(450).IsRequired();
        builder.Property(x => x.Status).HasMaxLength(24).IsRequired();

        builder.HasOne(x => x.Flashcard)
            .WithMany(f => f.ProgressRecords)
            .HasForeignKey(x => x.FlashcardId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.UserId, x.FlashcardId }).IsUnique();
        builder.HasIndex(x => x.NextReviewDateUtc);
    }
}

public class ArticleNoteConfiguration : IEntityTypeConfiguration<ArticleNote>
{
    public void Configure(EntityTypeBuilder<ArticleNote> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(180).IsRequired();
        builder.Property(x => x.Slug).HasMaxLength(200).IsRequired();
        builder.Property(x => x.Category).HasMaxLength(ArticleLabels.MaxStored).IsRequired();
        builder.Property(x => x.Tags).HasMaxLength(ArticleLabels.MaxStored);
        builder.Property(x => x.Summary).HasMaxLength(400).IsRequired();
        builder.Property(x => x.SourceAuthorOrReference).HasMaxLength(150);
        builder.Property(x => x.OptionalScanImagePath).HasMaxLength(260);
        builder.Property(x => x.DeletedBy).HasMaxLength(150);

        builder.HasIndex(x => x.Slug).IsUnique();
        builder.HasIndex(x => new { x.IsPublished, x.CreatedAtUtc });
    }
}

public class DailyPuzzleConfiguration : IEntityTypeConfiguration<DailyPuzzle>
{
    public void Configure(EntityTypeBuilder<DailyPuzzle> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Title).HasMaxLength(150).IsRequired();
        builder.Property(x => x.Description).HasMaxLength(500).IsRequired();
        builder.Property(x => x.CardsJson).HasMaxLength(4000).IsRequired();
        builder.Property(x => x.SolutionOrderCsv).HasMaxLength(40).IsRequired();
        builder.Property(x => x.Hint).HasMaxLength(300);

        builder.HasIndex(x => x.PuzzleDate);
    }
}

public class DailyPuzzleAttemptConfiguration : IEntityTypeConfiguration<DailyPuzzleAttempt>
{
    public void Configure(EntityTypeBuilder<DailyPuzzleAttempt> builder)
    {
        builder.HasKey(x => x.Id);
        builder.Property(x => x.UserId).HasMaxLength(450);
        builder.Property(x => x.PlayerName).HasMaxLength(100).IsRequired();

        builder.HasOne(x => x.DailyPuzzle)
            .WithMany(p => p.Attempts)
            .HasForeignKey(x => x.DailyPuzzleId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasIndex(x => new { x.DailyPuzzleId, x.ElapsedMilliseconds });
    }
}
