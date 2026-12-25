using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Nights.Data;
using Nights.Infrastructure.Security;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>
/// AdminController -> Service -> ApplicationDbContext katmanlı mimarisine uygun,
/// granüler Permission-Based Authorization matrisini, rol şablonlarını ve güvenlik korumalarını
/// (Self-Lockout, SuperAdmin koruması, anlık SecurityStamp yenileme, TRT AuditLog) yöneten servis.
/// </summary>
public sealed class PermissionManagementService : IPermissionManagementService
{
    private readonly ApplicationDbContext _context;
    private readonly UserManager<IdentityUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IProfileService _profileService;
    private readonly IAuditLogService _auditLogService;
    private readonly IMemoryCache _cache;
    private readonly IAccountDataService _accountData;
    private readonly ILogger<PermissionManagementService> _logger;

    public PermissionManagementService(
        ApplicationDbContext context,
        UserManager<IdentityUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IProfileService profileService,
        IAuditLogService auditLogService,
        IMemoryCache cache,
        IAccountDataService accountData,
        ILogger<PermissionManagementService> logger)
    {
        _context = context;
        _userManager = userManager;
        _roleManager = roleManager;
        _profileService = profileService;
        _auditLogService = auditLogService;
        _cache = cache;
        _accountData = accountData;
        _logger = logger;
    }

    public async Task<AdminUsersMatrixPageViewModel> GetMatrixPageAsync(
        string actorUserId,
        bool actorIsSuperAdmin,
        CancellationToken ct = default)
    {
        var nowUtc = DateTimeOffset.UtcNow;
        var totalCatalog = Permissions.AllPermissions.Count;

        // N+1 sorgu olmadan tüm kullanıcı, rol, claim, profil ve kayıt tarihi bilgilerini tek seferde çek
        var users = await _context.Users
            .AsNoTracking()
            .ToListAsync(ct);

        var roleBindings = await (
            from ur in _context.UserRoles.AsNoTracking()
            join r in _context.Roles.AsNoTracking() on ur.RoleId equals r.Id
            select new { ur.UserId, RoleName = r.Name ?? string.Empty }
        ).ToListAsync(ct);

        var userClaims = await _context.UserClaims
            .AsNoTracking()
            .Select(c => new { c.UserId, c.ClaimType, c.ClaimValue })
            .ToListAsync(ct);

        var profiles = await _context.UserProfiles
            .AsNoTracking()
            .ToDictionaryAsync(p => p.UserId, StringComparer.Ordinal, ct);

        var registrationLogs = await _context.SystemAuditLogs
            .AsNoTracking()
            .Where(l => l.Category == "UserRegistered" && l.TargetEntityId != null)
            .GroupBy(l => l.TargetEntityId!)
            .Select(g => new { UserId = g.Key, RegisteredUtc = g.Min(x => x.TimestampUtc) })
            .ToDictionaryAsync(x => x.UserId, x => x.RegisteredUtc, StringComparer.Ordinal, ct);

        var rolesByUser = roleBindings
            .GroupBy(x => x.UserId, StringComparer.Ordinal)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.RoleName).ToHashSet(StringComparer.OrdinalIgnoreCase),
                StringComparer.Ordinal);

        var claimsByUser = userClaims
            .GroupBy(x => x.UserId, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.Ordinal);

        var rows = new List<AdminUserMatrixRowViewModel>(users.Count);
        var adminCount = 0;
        var contributorCount = 0;
        var lockedCount = 0;

        foreach (var user in users)
        {
            rolesByUser.TryGetValue(user.Id, out var roles);
            roles ??= new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            claimsByUser.TryGetValue(user.Id, out var rawClaims);

            var grantedClaims = new HashSet<string>(StringComparer.Ordinal);
            var deniedClaims = new HashSet<string>(StringComparer.Ordinal);
            var legacyDivanClaims = new HashSet<string>(StringComparer.Ordinal);
            DateTime? claimRegisteredUtc = null;

            if (rawClaims != null)
            {
                foreach (var c in rawClaims)
                {
                    if (string.IsNullOrEmpty(c.ClaimType) || string.IsNullOrEmpty(c.ClaimValue))
                        continue;

                    if (c.ClaimType == Permissions.ClaimType)
                        grantedClaims.Add(c.ClaimValue);
                    else if (c.ClaimType == Permissions.DenyClaimType)
                        deniedClaims.Add(c.ClaimValue);
                    else if (c.ClaimType == DivanPermissions.ClaimType)
                        legacyDivanClaims.Add(c.ClaimValue);
                    else if (c.ClaimType == "RegisteredAtUtc" && DateTime.TryParse(c.ClaimValue, null, System.Globalization.DateTimeStyles.RoundtripKind, out var parsedReg))
                        claimRegisteredUtc = parsedReg.ToUniversalTime();
                }
            }

            var isSuperAdmin = roles.Contains(DivanPermissions.RoleSuperAdmin);
            var isFullAdmin = isSuperAdmin || roles.Contains(DivanPermissions.RoleAdmin);
            var isLegacyWriter = roles.Contains(DivanPermissions.RoleJournalWriter) ||
                                 roles.Contains(DivanPermissions.RoleLegacyNoteContributor) ||
                                 legacyDivanClaims.Contains(DivanPermissions.CanAccessJournal);

            var effective = ComputeEffectivePermissions(isSuperAdmin, isFullAdmin, isLegacyWriter, grantedClaims, deniedClaims);

            var isLocked = user.LockoutEnd.HasValue && user.LockoutEnd.Value > nowUtc;
            var hasElevatedCustomPerm = !isFullAdmin && effective.Any(p => !Permissions.DefaultMemberPermissions.Contains(p));
            var isModeratorStyle = !isFullAdmin && effective.Contains(Permissions.Admin.Access);

            if (isFullAdmin) adminCount++;
            if (hasElevatedCustomPerm) contributorCount++;
            if (isLocked) lockedCount++;

            var (badgeText, badgeVariant) = ResolveRoleBadge(isSuperAdmin, isFullAdmin, isModeratorStyle, hasElevatedCustomPerm);

            var avatarKey = profiles.TryGetValue(user.Id, out var prof) && !string.IsNullOrWhiteSpace(prof.AvatarKey)
                ? prof.AvatarKey
                : "seyyah";
            var avatarInfo = _profileService.GetAvatarInfo(avatarKey);

            DateTime? regUtc = claimRegisteredUtc;
            if (!regUtc.HasValue && registrationLogs.TryGetValue(user.Id, out var auditRegUtc))
            {
                regUtc = auditRegUtc;
            }
            if (!regUtc.HasValue && prof != null)
            {
                regUtc = prof.UpdatedAtUtc;
            }

            var regFormatted = regUtc.HasValue
                ? $"{AuditLogService.ToTurkeyTime(regUtc.Value):dd.MM.yyyy HH:mm} TRT"
                : "Kurulum Kaydı";

            var filterCategory = isLocked
                ? "locked"
                : isFullAdmin
                    ? "admin"
                    : hasElevatedCustomPerm
                        ? "contributor"
                        : "member";

            rows.Add(new AdminUserMatrixRowViewModel
            {
                UserId = user.Id,
                UserName = user.UserName ?? "Kullanıcı",
                Email = user.Email ?? string.Empty,
                AvatarKey = avatarInfo.Key,
                AvatarIcon = avatarInfo.Icon,
                AvatarLabel = avatarInfo.Label,
                AvatarImagePath = avatarInfo.ImagePath,
                RoleMode = isFullAdmin ? "Admin" : "Custom",
                RoleBadgeText = badgeText,
                RoleBadgeVariant = badgeVariant,
                FilterCategory = filterCategory,
                IsFullAdminRole = isFullAdmin,
                IsSuperAdmin = isSuperAdmin,
                IsCustomContributor = hasElevatedCustomPerm,
                IsLockedOut = isLocked,
                IsSelf = string.Equals(user.Id, actorUserId, StringComparison.Ordinal),
                IsProtectedFromActor = isSuperAdmin && !actorIsSuperAdmin,
                ActivePermissionCount = effective.Count,
                TotalPermissionCount = totalCatalog,
                RegisteredAtTrt = regFormatted,
                EffectivePermissions = effective.OrderBy(x => x, StringComparer.Ordinal).ToList()
            });
        }

        var orderedRows = rows
            .OrderByDescending(u => u.IsSuperAdmin)
            .ThenByDescending(u => u.IsFullAdminRole)
            .ThenByDescending(u => u.IsCustomContributor)
            .ThenBy(u => u.UserName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return new AdminUsersMatrixPageViewModel
        {
            TotalUsersCount = users.Count,
            AdminUsersCount = adminCount,
            ContributorUsersCount = contributorCount,
            LockedUsersCount = lockedCount,
            CurrentActorUserId = actorUserId,
            IsCurrentSuperAdmin = actorIsSuperAdmin,
            TotalCatalogPermissionsCount = totalCatalog,
            PermissionGroups = Permissions.GroupedCatalog,
            RoleTemplates = Permissions.RoleTemplates,
            Users = orderedRows
        };
    }

    public async Task<(bool Success, string Message)> SaveUserPermissionsAsync(
        SaveUserPermissionMatrixInput input,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(input.UserId);
        if (user == null)
        {
            return (false, "Kullanıcı bulunamadı.");
        }

        var currentRoles = await _userManager.GetRolesAsync(user);
        var targetIsSuperAdmin = currentRoles.Contains(DivanPermissions.RoleSuperAdmin);
        var targetWasAdmin = targetIsSuperAdmin || currentRoles.Contains(DivanPermissions.RoleAdmin);
        var isSelf = string.Equals(user.Id, actorUserId, StringComparison.Ordinal);

        var requestedAdminMode = string.Equals(input.RoleMode, "Admin", StringComparison.OrdinalIgnoreCase);
        var rawRequestedList = (input.GrantedPermissions ?? new List<string>())
            .Where(p => !string.IsNullOrWhiteSpace(p))
            .Select(p => p.Trim())
            .ToList();

        if (rawRequestedList.Any(p => !Permissions.AllPermissions.Contains(p)))
        {
            return (false, "Geçersiz veya katalogda tanımlı olmayan izin kodu gönderildi.");
        }

        var requestedGrants = rawRequestedList.ToHashSet(StringComparer.Ordinal);

        // 1. Güvenlik Koruması: SuperAdmin ve Admin rol atama/değiştirme koruması
        if (targetIsSuperAdmin && !actorIsSuperAdmin)
        {
            return (false, "Kurucu SuperAdmin hesabının yetkileri yalnızca SuperAdmin tarafından yönetilebilir.");
        }

        if (!actorIsSuperAdmin)
        {
            if (targetWasAdmin && !isSelf)
            {
                return (false, "Diğer yönetici (Admin) hesaplarının yetkileri yalnızca SuperAdmin tarafından değiştirilebilir.");
            }

            if (requestedAdminMode && !(isSelf && targetWasAdmin))
            {
                return (false, "Tam Yönetici (Admin) rolü yalnızca SuperAdmin tarafından atanabilir.");
            }
        }

        // 2. Güvenlik Koruması: Kendi Kendini Kilitleme (Self-Lockout) Engeli
        if (isSelf)
        {
            if (targetWasAdmin && !requestedAdminMode)
            {
                return (false, "Güvenlik koruması: Kendi hesabınızın Admin rolünü kaldıramazsınız.");
            }

            if (!requestedAdminMode &&
                (!requestedGrants.Contains(Permissions.Admin.Access) ||
                 !requestedGrants.Contains(Permissions.Admin.UsersManage)))
            {
                return (false, "Güvenlik koruması: Kendi hesabınızın Admin.Access veya Admin.UsersManage izinlerini kaldıramazsınız.");
            }
        }

        // 3. Yetki Yükseltme Engeli: Admin olmayan bir yönetici, kendisinde bulunmayan bir izni
        // ne kendisine ne de başkasına verebilir ya da başkasından alabilir
        var actorPermissions = await GetEffectivePermissionsAsync(actorUserId, actorIsSuperAdmin);
        if (!requestedAdminMode)
        {
            var currentPermissions = await GetEffectivePermissionsAsync(user.Id, targetIsSuperAdmin);
            var changed = new HashSet<string>(requestedGrants, StringComparer.Ordinal);
            changed.SymmetricExceptWith(currentPermissions);
            var beyondActor = changed.Where(p => !actorPermissions.Contains(p)).ToList();
            if (beyondActor.Count > 0)
            {
                await _auditLogService.LogAsync(
                    category: "SecurityWarning",
                    summary: $"'{actorUserName}', kendisinde olmayan izinleri değiştirmeye çalıştı: {string.Join(", ", beyondActor.Take(5).Select(p => p.Replace(Permissions.Prefix, "")))}",
                    targetEntityType: "IdentityUser",
                    targetEntityId: user.Id,
                    logLevel: "Security",
                    username: actorUserName,
                    component: "PermissionManagementService",
                    ct: ct);
                return (false, "Yalnızca kendinizde bulunan izinleri verebilir veya kaldırabilirsiniz.");
            }
        }

        await EnsureRoleExistsAsync(DivanPermissions.RoleAdmin);

        var trtNow = $"{AuditLogService.ToTurkeyTime(DateTime.UtcNow):dd.MM.yyyy HH:mm} TRT";

        // Mevcut izin claim'lerini temizle (Permission, PermissionDeny, legacy divan_perm)
        var allExistingClaims = await _userManager.GetClaimsAsync(user);
        var claimsToClear = allExistingClaims
            .Where(c => c.Type is Permissions.ClaimType or Permissions.DenyClaimType or DivanPermissions.ClaimType)
            .ToList();

        if (claimsToClear.Count > 0)
        {
            await _userManager.RemoveClaimsAsync(user, claimsToClear);
        }

        if (requestedAdminMode)
        {
            // Tam Yönetici (Admin) modu: Admin rolü ata, eski yardımcı rolleri temizle
            var legacyRolesToRemove = currentRoles
                .Where(r => r is DivanPermissions.RoleJournalWriter or DivanPermissions.RoleLegacyNoteContributor)
                .ToList();
            if (legacyRolesToRemove.Count > 0)
            {
                await _userManager.RemoveFromRolesAsync(user, legacyRolesToRemove);
            }

            if (!currentRoles.Contains(DivanPermissions.RoleAdmin))
            {
                await _userManager.AddToRoleAsync(user, DivanPermissions.RoleAdmin);
            }

            await RefreshUserSessionStampAsync(user);

            if (!targetWasAdmin)
            {
                await _auditLogService.LogAsync(
                    category: "RoleAssigned",
                    summary: $"[{trtNow}] '{user.UserName}' kullanıcısına 'Admin (Tam Yönetici)' rolü atandı.",
                    targetEntityType: "IdentityUser",
                    targetEntityId: user.Id,
                    logLevel: "Security",
                    username: actorUserName,
                    component: "PermissionManagementService",
                    ct: ct);
            }

            await _auditLogService.LogAsync(
                category: "PermissionUpdated",
                summary: $"[{trtNow}] '{user.UserName}' tam yönetici yetkileriyle güncellendi ({Permissions.AllPermissions.Count}/{Permissions.AllPermissions.Count} İzin).",
                targetEntityType: "IdentityUser",
                targetEntityId: user.Id,
                logLevel: "Information",
                username: actorUserName,
                component: "PermissionManagementService",
                ct: ct);

            _logger.LogInformation("[PermissionManagement] '{User}' Admin rolüne güncellendi. Actor={Actor}", user.UserName, actorUserName);
            return (true, $"'{user.UserName}' hesabına Tam Yönetici (Admin) rolü ve tüm sistem izinleri tanımlandı.");
        }

        // Özel / Üye modu: Admin ve legacy rolleri kaldır, bireysel AspNetUserClaims izinlerini kaydet
        var managedRolesToRemove = currentRoles
            .Where(r => r is DivanPermissions.RoleAdmin or DivanPermissions.RoleSuperAdmin or DivanPermissions.RoleJournalWriter or DivanPermissions.RoleLegacyNoteContributor)
            .ToList();

        if (managedRolesToRemove.Count > 0)
        {
            await _userManager.RemoveFromRolesAsync(user, managedRolesToRemove);
        }

        var claimsToAdd = new List<Claim>();

        foreach (var granted in requestedGrants)
        {
            claimsToAdd.Add(new Claim(Permissions.ClaimType, granted));
        }

        // Varsayılan üye izinlerinden açıkça kaldırılanları PermissionDeny olarak işaretle
        foreach (var defPerm in Permissions.DefaultMemberPermissions)
        {
            if (!requestedGrants.Contains(defPerm))
            {
                claimsToAdd.Add(new Claim(Permissions.DenyClaimType, defPerm));
            }
        }

        if (claimsToAdd.Count > 0)
        {
            await _userManager.AddClaimsAsync(user, claimsToAdd);
        }

        await RefreshUserSessionStampAsync(user);

        if (targetWasAdmin)
        {
            await _auditLogService.LogAsync(
                category: "RoleAssigned",
                summary: $"[{trtNow}] '{user.UserName}' kullanıcısının Admin rolü kaldırılarak 'Özel / Üye' moduna geçirildi.",
                targetEntityType: "IdentityUser",
                targetEntityId: user.Id,
                logLevel: "Security",
                username: actorUserName,
                component: "PermissionManagementService",
                ct: ct);
        }

        var templateInfo = string.IsNullOrWhiteSpace(input.TemplateKey) ? "Özel Matris" : input.TemplateKey.Trim();
        var previewPerms = requestedGrants.Count > 0
            ? string.Join(", ", requestedGrants.OrderBy(x => x, StringComparer.Ordinal).Take(8).Select(p => p.Replace(Permissions.Prefix, "")))
              + (requestedGrants.Count > 8 ? $" (+{requestedGrants.Count - 8} izin)" : "")
            : "Hiçbir izin seçilmedi";

        await _auditLogService.LogAsync(
            category: "PermissionUpdated",
            summary: $"[{trtNow}] '{user.UserName}' granüler yetki matrisi güncellendi ({requestedGrants.Count}/{Permissions.AllPermissions.Count} İzin, Şablon: {templateInfo}). İzinler: {previewPerms}",
            targetEntityType: "IdentityUser",
            targetEntityId: user.Id,
            logLevel: "Information",
            username: actorUserName,
            component: "PermissionManagementService",
            ct: ct);

        _logger.LogInformation("[PermissionManagement] '{User}' özel izinleri kaydedildi ({Count} izin). Actor={Actor}",
            user.UserName, requestedGrants.Count, actorUserName);

        return (true, $"'{user.UserName}' kullanıcısının granüler izinleri ({requestedGrants.Count} / {Permissions.AllPermissions.Count}) kaydedildi ve aktif oturumu yenilendi.");
    }

    public async Task<(bool Success, bool IsLockedOut, string Message)> ToggleUserLockoutAsync(
        string targetUserId,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(targetUserId);
        if (user == null)
        {
            return (false, false, "Kullanıcı bulunamadı.");
        }

        if (string.Equals(user.Id, actorUserId, StringComparison.Ordinal))
        {
            return (false, false, "Güvenlik koruması: Kendi hesabınızı kilitleyemez veya askıya alamazsınız.");
        }

        if (!actorIsSuperAdmin && await IsAnyAdminAsync(user))
        {
            return (false, false, "Yönetici hesaplarını yalnızca SuperAdmin askıya alabilir.");
        }

        var currentlyLocked = await _userManager.IsLockedOutAsync(user);
        var trtNow = $"{AuditLogService.ToTurkeyTime(DateTime.UtcNow):dd.MM.yyyy HH:mm} TRT";

        if (currentlyLocked)
        {
            await _userManager.SetLockoutEndDateAsync(user, null);
            await _userManager.ResetAccessFailedCountAsync(user);
            await RefreshUserSessionStampAsync(user);

            await _auditLogService.LogAsync(
                category: "PermissionUpdated",
                summary: $"[{trtNow}] '{user.UserName}' hesabının kilidi/askı durumu kaldırıldı.",
                targetEntityType: "IdentityUser",
                targetEntityId: user.Id,
                logLevel: "Security",
                username: actorUserName,
                component: "PermissionManagementService",
                ct: ct);

            return (true, false, $"'{user.UserName}' hesabının kilidi kaldırıldı.");
        }

        await _userManager.SetLockoutEnabledAsync(user, true);
        await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddYears(10));
        await RefreshUserSessionStampAsync(user);

        await _auditLogService.LogAsync(
            category: "PermissionUpdated",
            summary: $"[{trtNow}] '{user.UserName}' hesabı yönetici tarafından askıya alındı (kilitlendi).",
            targetEntityType: "IdentityUser",
            targetEntityId: user.Id,
            logLevel: "Security",
            username: actorUserName,
            component: "PermissionManagementService",
            ct: ct);

        return (true, true, $"'{user.UserName}' hesabı askıya alındı ve aktif oturumu sonlandırıldı.");
    }

    public async Task<(bool Success, string Message)> ForceSignOutAsync(
        string targetUserId, string actorUserId, string actorUserName, bool actorIsSuperAdmin, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(targetUserId);
        if (user == null) return (false, "Kullanıcı bulunamadı.");
        if (user.Id == actorUserId) return (false, "Kendi oturumlarını Hesabım sayfasından kapatabilirsin.");
        if (!actorIsSuperAdmin && await IsAnyAdminAsync(user))
            return (false, "Yönetici oturumlarını yalnızca SuperAdmin kapatabilir.");

        await SessionCredential.RevokeAllAsync(_userManager, user);
        DivanPrincipalValidator.InvalidateUserStamp(_cache, user.Id);
        await _auditLogService.LogAsync("SessionsRevoked", $"'{user.UserName}' hesabının bütün oturumları kapatıldı.",
            "IdentityUser", user.Id, "Security", actorUserName, component: "PermissionManagementService", ct: ct);
        return (true, $"'{user.UserName}' bütün cihazlarda oturumdan çıkarıldı.");
    }

    public async Task<(bool Success, string Message)> DeleteUserAsync(
        string targetUserId, string confirmation, string actorUserId, string actorUserName, bool actorIsSuperAdmin, CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(targetUserId);
        if (user == null) return (false, "Kullanıcı bulunamadı.");
        if (user.Id == actorUserId) return (false, "Kendi hesabını Hesabım sayfasından silebilirsin.");
        if (!actorIsSuperAdmin && await IsAnyAdminAsync(user))
            return (false, "Yönetici hesaplarını yalnızca SuperAdmin silebilir.");
        if (!string.Equals(confirmation?.Trim(), user.Email, StringComparison.OrdinalIgnoreCase))
            return (false, "Silinmedi: yazdığın e-posta adresi hesapla eşleşmiyor.");

        var result = await _accountData.DeleteAccountAsync(user, actorUserName, ct);
        if (result.Success) DivanPrincipalValidator.InvalidateUserStamp(_cache, user.Id);
        return result;
    }

    public async Task<(bool Success, string Message, string? ResetCode, string? TargetEmail)> GeneratePasswordResetTokenAsync(
        string targetUserId,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(targetUserId);
        if (user == null || string.IsNullOrWhiteSpace(user.Email))
        {
            return (false, "Kullanıcı veya e-posta adresi bulunamadı.", null, null);
        }

        // Bağlantıyı üreten kişi hesabı ele geçirebileceği için yönetici hesapları ve
        // üretenden daha yetkili hesaplar SuperAdmin'e bırakılır
        if (!actorIsSuperAdmin && !string.Equals(user.Id, actorUserId, StringComparison.Ordinal))
        {
            var actorPermissions = await GetEffectivePermissionsAsync(actorUserId, false);
            var targetPermissions = await GetEffectivePermissionsAsync(user.Id, false);
            if (await IsAnyAdminAsync(user) || !targetPermissions.IsSubsetOf(actorPermissions))
            {
                return (false, "Bu hesabın şifre sıfırlama bağlantısını yalnızca SuperAdmin üretebilir.", null, null);
            }
        }

        var rawToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var encodedCode = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));
        var trtNow = $"{AuditLogService.ToTurkeyTime(DateTime.UtcNow):dd.MM.yyyy HH:mm} TRT";

        await _auditLogService.LogAsync(
            category: "PasswordResetRequested",
            summary: $"[{trtNow}] Yönetici '{actorUserName}', '{user.UserName}' için tek kullanımlık şifre sıfırlama bağlantısı üretti.",
            targetEntityType: "IdentityUser",
            targetEntityId: user.Id,
            logLevel: "Security",
            username: actorUserName,
            component: "PermissionManagementService",
            ct: ct);

        return (true, $"'{user.UserName}' için tek kullanımlık şifre sıfırlama bağlantısı üretildi.", encodedCode, user.Email);
    }

    private async Task<bool> IsAnyAdminAsync(IdentityUser user)
        => await _userManager.IsInRoleAsync(user, DivanPermissions.RoleSuperAdmin) ||
           await _userManager.IsInRoleAsync(user, DivanPermissions.RoleAdmin);

    /// <summary>Çerezdeki değil, veritabanındaki güncel izinler.</summary>
    private async Task<HashSet<string>> GetEffectivePermissionsAsync(string userId, bool isSuperAdmin)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null) return [];

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            (await _userManager.GetClaimsAsync(user))
                .Concat((await _userManager.GetRolesAsync(user)).Select(r => new Claim(ClaimTypes.Role, r))),
            authenticationType: "Permissions"));
        return Permissions.AllPermissions
            .Where(p => isSuperAdmin || Permissions.HasPermission(principal, p))
            .ToHashSet(StringComparer.Ordinal);
    }

    private static HashSet<string> ComputeEffectivePermissions(
        bool isSuperAdmin,
        bool isFullAdmin,
        bool isLegacyWriter,
        HashSet<string> grantedClaims,
        HashSet<string> deniedClaims)
    {
        var effective = new HashSet<string>(StringComparer.Ordinal);
        if (isSuperAdmin)
        {
            effective.UnionWith(Permissions.AllPermissions);
            return effective;
        }

        if (isFullAdmin)
        {
            foreach (var perm in Permissions.AllPermissions)
            {
                if (!deniedClaims.Contains(perm))
                {
                    effective.Add(perm);
                }
            }
            return effective;
        }

        foreach (var defPerm in Permissions.DefaultMemberPermissions)
        {
            if (!deniedClaims.Contains(defPerm))
            {
                effective.Add(defPerm);
            }
        }

        if (isLegacyWriter)
        {
            if (!deniedClaims.Contains(Permissions.Notlar.Read))
                effective.Add(Permissions.Notlar.Read);
            if (!deniedClaims.Contains(Permissions.Notlar.Write))
                effective.Add(Permissions.Notlar.Write);
        }

        foreach (var granted in grantedClaims)
        {
            if (!deniedClaims.Contains(granted) && Permissions.AllPermissions.Contains(granted))
            {
                effective.Add(granted);
            }
        }

        return effective;
    }

    private static (string BadgeText, string BadgeVariant) ResolveRoleBadge(
        bool isSuperAdmin,
        bool isFullAdmin,
        bool isModeratorStyle,
        bool hasElevatedCustomPerm)
    {
        if (isSuperAdmin)
            return ("Kurucu Yönetici (Admin)", "admin");
        if (isFullAdmin)
            return ("Tam Yönetici (Admin)", "admin");
        if (isModeratorStyle)
            return ("İçerik Moderatörü", "moderator");
        if (hasElevatedCustomPerm)
            return ("Özel İzinli Katkıcı", "contributor");

        return ("Standart Üye", "member");
    }

    private async Task EnsureRoleExistsAsync(string roleName)
    {
        if (!await _roleManager.RoleExistsAsync(roleName))
        {
            await _roleManager.CreateAsync(new IdentityRole(roleName));
        }
    }

    private async Task RefreshUserSessionStampAsync(IdentityUser user)
    {
        await _userManager.UpdateSecurityStampAsync(user);
        DivanPrincipalValidator.InvalidateUserStamp(_cache, user.Id);
    }
}
