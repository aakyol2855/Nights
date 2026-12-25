using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Infrastructure.Security;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

public sealed class AccountDataService(
    ApplicationDbContext db,
    UserManager<IdentityUser> users,
    IImageService images,
    ITasniflowService tasniflow,
    IAuditLogService audit,
    IMemoryCache cache) : IAccountDataService
{
    private const string DeletedName = "Silinmiş üye";

    private static readonly JsonSerializerOptions ExportJson = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    public async Task<byte[]> ExportAsync(IdentityUser user, CancellationToken ct = default)
    {
        var id = user.Id;
        var data = new
        {
            olusturulma = DateTime.UtcNow,
            hesap = new { user.UserName, user.Email, ikiAdimliDogrulama = user.TwoFactorEnabled },
            profil = await db.UserProfiles.AsNoTracking().Where(x => x.UserId == id)
                .Select(x => new { x.AvatarKey, x.Bio, x.UpdatedAtUtc }).ToListAsync(ct),
            notlar = await db.Notes.AsNoTracking().Where(x => x.UserId == id)
                .Select(x => new { x.Title, x.Content, x.Tags, gorunurluk = x.Visibility.ToString(), x.CreatedAt, x.UpdatedAt }).ToListAsync(ct),
            hatiralar = await db.Memories.AsNoTracking().Where(x => x.UserId == id)
                .Select(x => new { x.Title, x.Description, x.Location, x.MemoryDate, x.IsApproved, x.CreatedAt, gorsel = x.ImageFileName }).ToListAsync(ct),
            hatiraYorumlari = await db.MemoryComments.AsNoTracking().Where(x => x.UserId == id)
                .Select(x => new { x.MemoryId, x.Content, x.CreatedAtUtc }).ToListAsync(ct),
            yaziYorumlari = await db.NoteComments.AsNoTracking().Where(x => x.UserId == id)
                .Select(x => new { x.NoteId, x.ArticleNoteId, x.Content, x.IsApproved, x.CreatedAtUtc }).ToListAsync(ct),
            iletisimMesajlari = await db.ContactMessages.AsNoTracking().Where(x => x.UserId == id)
                .Select(x => new { x.Subject, x.Body, x.CreatedAtUtc }).ToListAsync(ct),
            tasniflow = new
            {
                listeler = await db.TasniflowLists.AsNoTracking().Where(x => x.UserId == id)
                    .Select(x => new { x.Id, x.Name, x.CreatedAtUtc }).ToListAsync(ct),
                gorevler = await db.TasniflowTasks.AsNoTracking().Where(x => x.UserId == id)
                    .Select(x => new { x.ListId, x.Title, x.Content, x.IsCompleted, x.DueDateUtc, x.ElapsedTimeMs, x.CreatedAtUtc }).ToListAsync(ct)
            },
            dilKartlari = await db.UserFlashcardProgresses.AsNoTracking().Where(x => x.UserId == id)
                .Select(x => new { x.FlashcardId, x.Status, x.ReviewCount, x.LastReviewedAtUtc }).ToListAsync(ct),
            oyunlar = new
            {
                skorlar = await db.GameScores.AsNoTracking().Where(x => x.UserId == id)
                    .Select(x => new { x.GameSlug, x.Difficulty, x.Score, x.DurationSeconds, x.AchievedAtUtc }).ToListAsync(ct),
                gunlukSudoku = await db.DailySudokuAttempts.AsNoTracking().Where(x => x.UserId == id)
                    .Select(x => new { x.PuzzleDate, x.IsCompleted, x.ElapsedSeconds, x.MistakeCount, x.Score }).ToListAsync(ct),
                gunlukBulmaca = await db.DailyPuzzleAttempts.AsNoTracking().Where(x => x.UserId == id)
                    .Select(x => new { x.DailyPuzzleId, x.ElapsedMilliseconds, x.SolvedAtUtc }).ToListAsync(ct),
                rozetler = await db.UserAchievements.AsNoTracking().Where(x => x.UserId == id)
                    .Select(x => new { x.Title, x.UnlockedAtUtc }).ToListAsync(ct),
                ilerleme = await db.GameProgresses.AsNoTracking().Where(x => x.UserId == id)
                    .Select(x => new { x.GameSlug, x.Data, x.UpdatedAtUtc }).ToListAsync(ct)
            }
        };
        return JsonSerializer.SerializeToUtf8Bytes(data, ExportJson);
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
            await db.NoteComments.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.Notes.IgnoreQueryFilters().Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.ContactMessages.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.TasniflowTasks.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.TasniflowLists.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.TasniflowUserProfiles.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
            await db.UserFlashcardProgresses.Where(x => x.UserId == id).ExecuteDeleteAsync(ct);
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
