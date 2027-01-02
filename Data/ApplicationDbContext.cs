using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nights.Models.Entities;

namespace Nights.Data;

public class ApplicationDbContext : IdentityDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Memory> Memories => Set<Memory>();
    public DbSet<MemoryComment> MemoryComments => Set<MemoryComment>();
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectTutorial> ProjectTutorials => Set<ProjectTutorial>();
    public DbSet<ActiveDemoSession> ActiveDemoSessions => Set<ActiveDemoSession>();
    public DbSet<Note> Notes => Set<Note>();
    public DbSet<NoteComment> NoteComments => Set<NoteComment>();
    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();
    public DbSet<SystemAuditLog> SystemAuditLogs => Set<SystemAuditLog>();
    public DbSet<GameScore> GameScores => Set<GameScore>();
    public DbSet<GameProgress> GameProgresses => Set<GameProgress>();
    public DbSet<GameSetting> GameSettings => Set<GameSetting>();
    public DbSet<MubarezeMatch> MubarezeMatches => Set<MubarezeMatch>();
    public DbSet<MubarezeMatchMove> MubarezeMatchMoves => Set<MubarezeMatchMove>();
    public DbSet<SeasonBadge> SeasonBadges => Set<SeasonBadge>();
    public DbSet<TasniflowList> TasniflowLists => Set<TasniflowList>();
    public DbSet<TasniflowTask> TasniflowTasks => Set<TasniflowTask>();
    public DbSet<TasniflowUserProfile> TasniflowUserProfiles => Set<TasniflowUserProfile>();

    // Faz 2 Modülleri: Dil Kartları, Notlar & Yazılar, Günlük Bulmaca
    public DbSet<Language> Languages => Set<Language>();
    public DbSet<Flashcard> Flashcards => Set<Flashcard>();
    public DbSet<FlashcardPack> FlashcardPacks => Set<FlashcardPack>();
    public DbSet<UserLanguageLevel> UserLanguageLevels => Set<UserLanguageLevel>();
    public DbSet<UserLanguageTest> UserLanguageTests => Set<UserLanguageTest>();
    public DbSet<UserFlashcardProgress> UserFlashcardProgresses => Set<UserFlashcardProgress>();
    public DbSet<ArticleNote> ArticleNotes => Set<ArticleNote>();
    public DbSet<ArticleHelpfulVote> ArticleHelpfulVotes => Set<ArticleHelpfulVote>();
    public DbSet<DailyPuzzle> DailyPuzzles => Set<DailyPuzzle>();
    public DbSet<DailyPuzzleAttempt> DailyPuzzleAttempts => Set<DailyPuzzleAttempt>();

    // Tıp kartları: paketler, kartlar, üyelerin tekrar durumu ve hata bildirimleri
    public DbSet<MedicalCardPack> MedicalCardPacks => Set<MedicalCardPack>();
    public DbSet<MedicalCard> MedicalCards => Set<MedicalCard>();
    public DbSet<MedicalCardProgress> MedicalCardProgresses => Set<MedicalCardProgress>();
    public DbSet<MedicalCardReport> MedicalCardReports => Set<MedicalCardReport>();

    // Oyunhane Genişlemesi & Gelişmiş Profil
    public DbSet<UserProfile> UserProfiles => Set<UserProfile>();
    public DbSet<UserAchievement> UserAchievements => Set<UserAchievement>();
    public DbSet<DailySudokuAttempt> DailySudokuAttempts => Set<DailySudokuAttempt>();
    public DbSet<GameRoomStat> GameRoomStats => Set<GameRoomStat>();
    public DbSet<TabooCard> TabooCards => Set<TabooCard>();

    // Site işletimi: ziyaret sayaçları ve iletişim gelen kutusu
    public DbSet<DailyPageView> DailyPageViews => Set<DailyPageView>();
    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        // EF Core Global Query Filters (Soft-Delete / Çöp Kutusu İzolasyonu)
        builder.Entity<Memory>().HasQueryFilter(m => !m.IsDeleted);
        builder.Entity<Project>().HasQueryFilter(p => !p.IsDeleted);
        builder.Entity<Note>().HasQueryFilter(n => !n.IsDeleted);
        builder.Entity<GameScore>().HasQueryFilter(g => !g.IsDeleted);
        builder.Entity<MubarezeMatch>().HasQueryFilter(m => !m.IsDeleted);
        builder.Entity<SeasonBadge>().HasQueryFilter(b => !b.IsDeleted);
        builder.Entity<ArticleNote>().HasQueryFilter(a => !a.IsDeleted);

        // İlişkili alt tablolar için eşleşen filtreler (EF Core 10622 uyarısını önler)
        builder.Entity<ArticleHelpfulVote>().HasQueryFilter(v => v.ArticleNote != null && !v.ArticleNote.IsDeleted);
        builder.Entity<MemoryComment>().HasQueryFilter(c => !c.IsDeleted && c.Memory != null && !c.Memory.IsDeleted);
        builder.Entity<ProjectTutorial>().HasQueryFilter(t => t.Project != null && !t.Project.IsDeleted);
        builder.Entity<ActiveDemoSession>().HasQueryFilter(s => s.Project != null && !s.Project.IsDeleted);
        builder.Entity<MubarezeMatchMove>().HasQueryFilter(mv => mv.Match != null && !mv.Match.IsDeleted);
        builder.Entity<NoteComment>().HasQueryFilter(c =>
            (c.Note == null || !c.Note.IsDeleted) &&
            (c.ArticleNote == null || !c.ArticleNote.IsDeleted));
    }
}
