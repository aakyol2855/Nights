using System.Globalization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Infrastructure.Security;
using Nights.Models.Entities;
using Nights.Services.Games;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class AccountDataService(
    ApplicationDbContext db,
    UserManager<IdentityUser> users,
    IImageService images,
    ITasniflowService tasniflow,
    IAuditLogService audit,
    IMemoryCache cache,
    IEnumerable<IGameModule> games) : IAccountDataService
{
    private const string DeletedName = "Silinmiş üye";

    public async Task<byte[]> ExportPdfAsync(IdentityUser user, bool english, CancellationToken ct = default)
    {
        var id = user.Id;
        string T(string tr, string en) => english ? en : tr;
        static string Join(params string?[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
        static string Clock(long seconds) => $"{seconds / 60}:{seconds % 60:00}";

        var pdf = new AccountPdf(PublicName.Of(user.UserName), user.Email ?? user.UserName ?? "", english);

        var profile = await db.UserProfiles.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == id, ct);
        if (!string.IsNullOrWhiteSpace(profile?.Bio))
            pdf.Add(T("Profil", "Profile"), [new(T("Biyografi", "Bio"), null, profile.Bio)]);

        pdf.Add(T("Notlar", "Notes"),
            (await db.Notes.AsNoTracking().Where(x => x.UserId == id).OrderByDescending(x => x.CreatedAt).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.Title,
                Join(pdf.Date(x.CreatedAt), x.Visibility == NoteVisibility.Public ? T("herkese açık", "public") : T("özel", "private"), x.Tags),
                x.Content)));

        pdf.Add(T("Hatıralar", "Memories"),
            (await db.Memories.AsNoTracking().Where(x => x.UserId == id).OrderByDescending(x => x.CreatedAt).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(string.IsNullOrWhiteSpace(x.Title) ? T("Hatıra", "Memory") : x.Title,
                Join(x.MemoryDate is { } d ? pdf.Day(d) : pdf.Date(x.CreatedAt), x.Location, x.IsApproved ? null : T("onay bekliyor", "awaiting approval")),
                x.Description,
                images.GetImageFile(x.ImageFileName, isPending: !x.IsApproved)?.fullPath)));

        var comments = await db.MemoryComments.AsNoTracking().Where(x => x.UserId == id)
            .Select(x => new { x.Content, x.CreatedAtUtc, Memory = true }).ToListAsync(ct);
        comments.AddRange(await db.NoteComments.AsNoTracking().Where(x => x.UserId == id)
            .Select(x => new { x.Content, x.CreatedAtUtc, Memory = false }).ToListAsync(ct));
        pdf.Add(T("Yorumlar", "Comments"), comments.OrderByDescending(x => x.CreatedAtUtc)
            .Select(x => new AccountPdf.Entry(x.Memory ? T("Hatıra yorumu", "Comment on a memory") : T("Yazı yorumu", "Comment on an article"),
                pdf.Date(x.CreatedAtUtc), x.Content)));

        pdf.Add(T("Faydalı bulduğun yazılar", "Articles you found helpful"),
            (await db.ArticleHelpfulVotes.AsNoTracking().Where(x => x.UserId == id)
                .Select(x => x.ArticleNote!.Title).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x)));

        pdf.Add(T("Gönderdiğin mesajlar", "Messages you sent"),
            (await db.ContactMessages.AsNoTracking().Where(x => x.UserId == id).OrderByDescending(x => x.CreatedAtUtc).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.Subject, pdf.Date(x.CreatedAtUtc), x.Body)));

        var lists = await db.TasniflowLists.AsNoTracking().Where(x => x.UserId == id).ToDictionaryAsync(x => x.Id, x => x.Name, ct);
        pdf.Add(T("Görevler", "Tasks"),
            (await db.TasniflowTasks.AsNoTracking().Where(x => x.UserId == id).OrderBy(x => x.IsCompleted).ThenByDescending(x => x.CreatedAtUtc).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.Title,
                Join(x.IsCompleted ? T("tamamlandı", "completed") : T("bekliyor", "pending"),
                    x.ListId is { } list ? lists.GetValueOrDefault(list) : null,
                    x.DueDateUtc is { } due ? T("bitiş ", "due ") + pdf.Date(due) : null,
                    x.ElapsedTimeMs > 0 ? T("harcanan süre ", "time spent ") + Clock((long)(x.ElapsedTimeMs / 1000)) : null),
                x.Content)));

        pdf.Add(T("Dil seviyeleri", "Language levels"),
            (await db.UserLanguageLevels.AsNoTracking().Include(x => x.Language).Where(x => x.UserId == id).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.Language?.Name ?? "", Join(LanguageLevelService.Name(x.Level),
                x.ProvenLevel > 0 ? T("sınavla geçilen: ", "passed by exam: ") + LanguageLevelService.Name(x.ProvenLevel) : null, pdf.Date(x.UpdatedAtUtc)))));

        pdf.Add(T("Dil testleri", "Language tests"),
            (await db.UserLanguageTests.AsNoTracking().Include(x => x.Language).Where(x => x.UserId == id).OrderByDescending(x => x.Id).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry($"{x.Language?.Name} {LanguageLevelService.Name(x.Level)}", Join($"{x.OwnCorrect}/{x.OwnTotal}",
                x.LowerTotal > 0 ? T("önceki seviyeler: ", "earlier levels: ") + $"{x.LowerCorrect}/{x.LowerTotal}" : null, pdf.Date(x.CreatedAtUtc)))));

        pdf.Add(T("Dil kartları", "Flashcards"),
            (await db.UserFlashcardProgresses.AsNoTracking().Include(x => x.Flashcard).Where(x => x.UserId == id)
                .OrderByDescending(x => x.LastReviewedAtUtc).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.Flashcard?.FrontWordOrPhrase ?? T("Silinmiş kart", "Deleted card"),
                Join(x.Flashcard?.BackMeaning, $"{x.ReviewCount} {T("tekrar", "reviews")}", pdf.Date(x.LastReviewedAtUtc)))));

        pdf.Add(T("Tıp kartları", "Medical cards"),
            (await db.MedicalCardProgresses.AsNoTracking().Where(x => x.UserId == id)
                .OrderByDescending(x => x.UpdatedAtUtc)
                .Select(x => new { x.CardKey, x.Reviews, x.UpdatedAtUtc, Front = db.MedicalCards.Where(c => c.Key == x.CardKey).Select(c => c.Front).FirstOrDefault() })
                .ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.Front ?? T("Silinmiş kart", "Deleted card"),
                Join($"{x.Reviews} {T("tekrar", "reviews")}", pdf.Date(x.UpdatedAtUtc)))));

        pdf.Add(T("Tıp kartı hata bildirimleri", "Medical card reports"),
            (await db.MedicalCardReports.AsNoTracking().Where(x => x.UserId == id)
                .OrderByDescending(x => x.CreatedAtUtc)
                .Select(x => new { x.Text, x.CreatedAtUtc, Front = db.MedicalCards.Where(c => c.Key == x.CardKey).Select(c => c.Front).FirstOrDefault() })
                .ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.Front ?? T("Silinmiş kart", "Deleted card"),
                Join(x.Text, pdf.Date(x.CreatedAtUtc)))));

        var titles = games.ToDictionary(x => x.Slug, x => x.Title);
        pdf.Add(T("Oyun skorları", "Game scores"),
            (await db.GameScores.AsNoTracking().Where(x => x.UserId == id).OrderByDescending(x => x.AchievedAtUtc).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry($"{titles.GetValueOrDefault(x.GameSlug, x.GameSlug)}: {x.Score} {T("puan", "points")}",
                Join(pdf.Date(x.AchievedAtUtc), x.DurationSeconds > 0 ? T("süre ", "time ") + Clock((long)x.DurationSeconds) : null))));

        pdf.Add(T("Günlük Sudoku", "Daily Sudoku"),
            (await db.DailySudokuAttempts.AsNoTracking().Where(x => x.UserId == id).OrderByDescending(x => x.PuzzleDate).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.PuzzleDate.ToString("d MMMM yyyy", CultureInfo.GetCultureInfo(english ? "en-US" : "tr-TR")),
                Join(x.IsCompleted ? T("çözüldü", "solved") : T("çözülemedi", "not solved"), T("süre ", "time ") + Clock((long)x.ElapsedSeconds),
                    $"{x.MistakeCount} {T("hata", "mistakes")}"))));

        pdf.Add(T("Rozetler", "Badges"),
            (await db.UserAchievements.AsNoTracking().Where(x => x.UserId == id).OrderByDescending(x => x.UnlockedAtUtc).ToListAsync(ct))
            .Select(x => new AccountPdf.Entry(x.Title, pdf.Date(x.UnlockedAtUtc))));

        return await Task.Run(pdf.Render, ct);
    }

    public async Task<(bool Success, string Message)> DeleteAccountAsync(IdentityUser user, string performedBy, CancellationToken ct = default)
    {
        if (await users.IsInRoleAsync(user, DivanPermissions.RoleSuperAdmin))
            return (false, "Kurucu SuperAdmin hesabı silinemez.");

        var id = user.Id;
        var memoryFiles = await db.Memories.IgnoreQueryFilters().Where(m => m.UserId == id)
            .Select(m => m.ImageFileName).ToListAsync(ct);
        await tasniflow.RemoveAvatarAsync(id, ct);

        IdentityResult result = IdentityResult.Success;
        // Yeniden deneme stratejisi açıkken birden çok adım ancak bu blok içinde tek işlem olabilir
        await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync(ct);

            await db.MemoryComments.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.Memories.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.ArticleHelpfulVotes.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.NoteComments.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.Notes.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.ContactMessages.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.TasniflowTasks.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.TasniflowLists.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.TasniflowUserProfiles.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.UserFlashcardProgresses.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.UserLanguageLevels.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.UserLanguageTests.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.MedicalCardProgresses.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.MedicalCardReports.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.GameScores.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.GameProgresses.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.GameRoomStats.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.DailySudokuAttempts.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.DailyPuzzleAttempts.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.UserAchievements.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.SeasonBadges.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.UserProfiles.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);

            // Karşılıklı maçlar rakibin de geçmişidir: silinmez, adı çıkarılır; süren maç iptal edilir
            await db.MubarezeMatches.IgnoreQueryFilters()
                .Where(m => (m.ChallengerUserId == id || m.OpponentUserId == id) && (m.Status == "Active" || m.Status == "Pending"))
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.Status, "Cancelled"), ct);
            await db.MubarezeMatches.IgnoreQueryFilters().Where(m => m.ChallengerUserId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.ChallengerUserId, "deleted").SetProperty(m => m.ChallengerUserName, DeletedName), ct);
            await db.MubarezeMatches.IgnoreQueryFilters().Where(m => m.OpponentUserId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.OpponentUserId, "deleted").SetProperty(m => m.OpponentUserName, DeletedName), ct);
            await db.MubarezeMatches.IgnoreQueryFilters().Where(m => m.WinnerUserId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.WinnerUserId, "deleted").SetProperty(m => m.WinnerUserName, DeletedName), ct);
            await db.MubarezeMatchMoves.IgnoreQueryFilters().Where(m => m.ActorUserId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(m => m.ActorUserId, "deleted").SetProperty(m => m.ActorUserName, DeletedName), ct);

            result = await users.DeleteAsync(user);
            if (result.Succeeded) await tx.CommitAsync(ct);
        });

        if (!result.Succeeded)
            return (false, string.Join(" ", result.Errors.Select(e => e.Description)));

        // Dosyalar ancak kayıtlar kesin silindikten sonra kaldırılır
        foreach (var file in memoryFiles) images.DeleteFromTrash(file);
        cache.Remove(DivanPrincipalValidator.GetCacheKey(id));
        cache.Remove(MemoryService.ApprovedMemoriesCacheKey);

        await audit.LogAsync(
            category: "UserDeleted",
            summary: "Bir üye hesabı ve bağlı tüm kayıtları kalıcı olarak silindi.",
            targetEntityType: "IdentityUser",
            targetEntityId: id,
            logLevel: "Warning",
            username: performedBy,
            component: "AccountDataService",
            ct: ct);
        return (true, "Hesap ve bağlı tüm kayıtlar kalıcı olarak silindi.");
    }
}
