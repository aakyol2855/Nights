using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Nights.Infrastructure.Security;
using Nights.Models.ViewModels;
using Nights.Security;
using Nights.Services.Interfaces;

namespace Nights.Services.Implementations;

/// <summary>
/// Granüler rol (SuperAdmin, Admin, JournalWriter, User), modül yetkisi (divan_perm claim)
/// ve güvenli şifre sıfırlama tokeni üretim servisi.
/// </summary>
public class UserService : IUserService
{
    private readonly UserManager<IdentityUser> _userManager;
    private readonly RoleManager<IdentityRole> _roleManager;
    private readonly IAuditLogService _auditLogService;
    private readonly IMemoryCache _cache;
    private readonly ILogger<UserService> _logger;

    public UserService(
        UserManager<IdentityUser> userManager,
        RoleManager<IdentityRole> roleManager,
        IAuditLogService auditLogService,
        IMemoryCache cache,
        ILogger<UserService> logger)
    {
        _userManager = userManager;
        _roleManager = roleManager;
        _auditLogService = auditLogService;
        _cache = cache;
        _logger = logger;
    }

    public async Task<List<UserPermissionViewModel>> GetUsersWithPermissionsAsync()
    {
        var users = await _userManager.Users.AsNoTracking().ToListAsync();
        var list = new List<UserPermissionViewModel>(users.Count);

        foreach (var user in users)
        {
            var roles = await _userManager.GetRolesAsync(user);
            var claims = await _userManager.GetClaimsAsync(user);
            var permClaims = claims
                .Where(c => c.Type == DivanPermissions.ClaimType)
                .Select(c => c.Value)
                .ToHashSet(StringComparer.Ordinal);

            var explicitGrantedPerms = claims
                .Where(c => c.Type == Permissions.ClaimType)
                .Select(c => c.Value)
                .ToHashSet(StringComparer.Ordinal);

            var explicitDeniedPerms = claims
                .Where(c => c.Type == Permissions.DenyClaimType)
                .Select(c => c.Value)
                .ToHashSet(StringComparer.Ordinal);

            var isSuperAdmin = roles.Contains(DivanPermissions.RoleSuperAdmin);
            var isAdmin = isSuperAdmin || roles.Contains(DivanPermissions.RoleAdmin);
            var isJournalWriter = roles.Contains(DivanPermissions.RoleJournalWriter) ||
                                  roles.Contains(DivanPermissions.RoleLegacyNoteContributor);

            var primaryRole = isSuperAdmin
                ? DivanPermissions.RoleSuperAdmin
                : isAdmin
                    ? DivanPermissions.RoleAdmin
                    : isJournalWriter
                        ? DivanPermissions.RoleJournalWriter
                        : "User";

            var effectivePerms = new HashSet<string>(StringComparer.Ordinal);
            if (isSuperAdmin)
            {
                effectivePerms.UnionWith(Permissions.AllPermissions);
            }
            else if (isAdmin)
            {
                foreach (var perm in Permissions.AllPermissions)
                {
                    if (!explicitDeniedPerms.Contains(perm))
                        effectivePerms.Add(perm);
                }
            }
            else
            {
                foreach (var defPerm in Permissions.DefaultMemberPermissions)
                {
                    if (!explicitDeniedPerms.Contains(defPerm))
                        effectivePerms.Add(defPerm);
                }

                if (isJournalWriter || permClaims.Contains(DivanPermissions.CanAccessJournal))
                {
                    if (!explicitDeniedPerms.Contains(Permissions.Notlar.Read))
                        effectivePerms.Add(Permissions.Notlar.Read);
                    if (!explicitDeniedPerms.Contains(Permissions.Notlar.Write))
                        effectivePerms.Add(Permissions.Notlar.Write);
                }

                foreach (var p in explicitGrantedPerms)
                {
                    if (!explicitDeniedPerms.Contains(p) && Permissions.AllPermissions.Contains(p))
                        effectivePerms.Add(p);
                }
            }

            var canJournal = isSuperAdmin || isAdmin || isJournalWriter ||
                             permClaims.Contains(DivanPermissions.CanAccessJournal) ||
                             effectivePerms.Contains(Permissions.Notlar.Read);

            list.Add(new UserPermissionViewModel
            {
                UserId = user.Id,
                UserName = user.UserName ?? "Kullanıcı",
                Email = user.Email ?? string.Empty,
                PrimaryRole = primaryRole,
                IsSuperAdmin = isSuperAdmin,
                IsAdmin = isAdmin,
                HasNoteAccess = canJournal,
                CanAccessJournal = canJournal,
                CanManageUsers = isSuperAdmin || permClaims.Contains(DivanPermissions.CanManageUsers) || effectivePerms.Contains(Permissions.Admin.UsersManage),
                CanManageGamesAndSettings = isSuperAdmin || permClaims.Contains(DivanPermissions.CanManageGamesAndSettings) || effectivePerms.Contains(Permissions.Oyunhane.Manage),
                CanManageContent = isSuperAdmin || permClaims.Contains(DivanPermissions.CanManageContent) || effectivePerms.Contains(Permissions.Admin.Write),
                EffectivePermissions = effectivePerms
            });
        }

        return list
            .OrderByDescending(u => u.IsSuperAdmin)
            .ThenByDescending(u => u.IsAdmin)
            .ThenBy(u => u.UserName)
            .ToList();
    }

    public async Task<(bool success, bool hasAccess, string message)> ToggleNoteAccessAsync(string userId, string? performedBy = null)
    {
        var user = await _userManager.FindByIdAsync(userId);
        if (user == null)
        {
            return (false, false, "Kullanıcı bulunamadı.");
        }

        if (await _userManager.IsInRoleAsync(user, DivanPermissions.RoleSuperAdmin) ||
            await _userManager.IsInRoleAsync(user, DivanPermissions.RoleAdmin))
        {
            return (false, true, "Yönetici rollerinin Günlük erişimi zaten açıktır.");
        }

        await EnsureRoleExistsAsync(DivanPermissions.RoleJournalWriter);
        var hasRole = await _userManager.IsInRoleAsync(user, DivanPermissions.RoleJournalWriter) ||
                      await _userManager.IsInRoleAsync(user, DivanPermissions.RoleLegacyNoteContributor);

        if (hasRole)
        {
            if (await _userManager.IsInRoleAsync(user, DivanPermissions.RoleJournalWriter))
                await _userManager.RemoveFromRoleAsync(user, DivanPermissions.RoleJournalWriter);
            if (await _userManager.IsInRoleAsync(user, DivanPermissions.RoleLegacyNoteContributor))
                await _userManager.RemoveFromRoleAsync(user, DivanPermissions.RoleLegacyNoteContributor);
        }
        else
        {
            await _userManager.AddToRoleAsync(user, DivanPermissions.RoleJournalWriter);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        DivanPrincipalValidator.InvalidateUserStamp(_cache, user.Id);
        var newState = !hasRole;

        await _auditLogService.LogAsync(
            category: "UserPermissionsUpdated",
            summary: $"'{user.UserName}' için Günlük (Varaklar) erişimi {(newState ? "verildi" : "kaldırıldı")}.",
            targetEntityType: "IdentityUser",
            targetEntityId: user.Id,
            logLevel: "Information",
            username: performedBy,
            component: "UserService");

        return (true, newState, newState
            ? "Kullanıcıya Günlük (Varaklar) yazma ve yarı özel notları görme izni verildi."
            : "Kullanıcının Günlük erişim izni kaldırıldı.");
    }

    public async Task<(bool success, string message)> UpdateUserPermissionsAsync(
        UpdateUserPermissionsInputModel model,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(model.UserId);
        if (user == null)
            return (false, "Kullanıcı bulunamadı.");

        var targetIsSuperAdmin = await _userManager.IsInRoleAsync(user, DivanPermissions.RoleSuperAdmin);
        var targetIsAdmin = await _userManager.IsInRoleAsync(user, DivanPermissions.RoleAdmin);

        // Yetki yükseltme koruması: SuperAdmin olmayan bir Admin, SuperAdmin/Admin hesaplarını değiştiremez veya terfi ettiremez
        if (!actorIsSuperAdmin)
        {
            if (targetIsSuperAdmin || targetIsAdmin)
                return (false, "Yalnızca SuperAdmin diğer yönetici hesaplarının yetkilerini değiştirebilir.");

            if (model.Role is DivanPermissions.RoleSuperAdmin or DivanPermissions.RoleAdmin)
                return (false, "Yalnızca SuperAdmin yönetici rolü atayabilir.");
        }

        if (user.Id == actorUserId && targetIsSuperAdmin && model.Role != DivanPermissions.RoleSuperAdmin)
        {
            return (false, "Kendi SuperAdmin yetkinizi kaldıramazsınız.");
        }

        var normalizedRole = model.Role switch
        {
            DivanPermissions.RoleSuperAdmin => DivanPermissions.RoleSuperAdmin,
            DivanPermissions.RoleAdmin => DivanPermissions.RoleAdmin,
            DivanPermissions.RoleJournalWriter => DivanPermissions.RoleJournalWriter,
            _ => "User"
        };

        // Gerekli rolleri hazırla
        foreach (var r in new[] { DivanPermissions.RoleSuperAdmin, DivanPermissions.RoleAdmin, DivanPermissions.RoleJournalWriter })
        {
            await EnsureRoleExistsAsync(r);
        }

        // Mevcut yönetilen rolleri temizle
        var currentRoles = await _userManager.GetRolesAsync(user);
        var managedRoles = new[]
        {
            DivanPermissions.RoleSuperAdmin,
            DivanPermissions.RoleAdmin,
            DivanPermissions.RoleJournalWriter,
            DivanPermissions.RoleLegacyNoteContributor
        };
        var rolesToRemove = currentRoles.Where(r => managedRoles.Contains(r)).ToList();
        if (rolesToRemove.Count > 0)
        {
            await _userManager.RemoveFromRolesAsync(user, rolesToRemove);
        }

        // Yeni rolü ata
        if (normalizedRole == DivanPermissions.RoleSuperAdmin)
        {
            await _userManager.AddToRolesAsync(user, [DivanPermissions.RoleSuperAdmin, DivanPermissions.RoleAdmin]);
        }
        else if (normalizedRole == DivanPermissions.RoleAdmin)
        {
            await _userManager.AddToRoleAsync(user, DivanPermissions.RoleAdmin);
        }
        else if (normalizedRole == DivanPermissions.RoleJournalWriter)
        {
            await _userManager.AddToRoleAsync(user, DivanPermissions.RoleJournalWriter);
        }

        // Mevcut divan_perm ve Permission / PermissionDeny claim'lerini sıfırla ve yenilerini ekle
        var existingClaims = (await _userManager.GetClaimsAsync(user))
            .Where(c => c.Type == DivanPermissions.ClaimType ||
                        c.Type == Permissions.ClaimType ||
                        c.Type == Permissions.DenyClaimType)
            .ToList();
        if (existingClaims.Count > 0)
        {
            await _userManager.RemoveClaimsAsync(user, existingClaims);
        }

        var newClaims = new List<Claim>();
        if (normalizedRole == DivanPermissions.RoleAdmin)
        {
            if (model.CanAccessJournal) newClaims.Add(new Claim(DivanPermissions.ClaimType, DivanPermissions.CanAccessJournal));
            if (model.CanManageUsers) newClaims.Add(new Claim(DivanPermissions.ClaimType, DivanPermissions.CanManageUsers));
            if (model.CanManageGamesAndSettings) newClaims.Add(new Claim(DivanPermissions.ClaimType, DivanPermissions.CanManageGamesAndSettings));
            if (model.CanManageContent) newClaims.Add(new Claim(DivanPermissions.ClaimType, DivanPermissions.CanManageContent));
        }
        else if (normalizedRole == "User" && model.CanAccessJournal)
        {
            newClaims.Add(new Claim(DivanPermissions.ClaimType, DivanPermissions.CanAccessJournal));
        }

        // Evrensel İzin Matrisi (Permissions.*) — Admin/SuperAdmin zaten tüm izinlere otomatik sahiptir
        if (model.HasPermissionMatrix && normalizedRole is not (DivanPermissions.RoleSuperAdmin or DivanPermissions.RoleAdmin))
        {
            var rawSelected = (model.GrantedPermissions ?? [])
                .Where(p => !string.IsNullOrWhiteSpace(p))
                .Select(p => p.Trim())
                .ToList();

            if (rawSelected.Any(p => !Permissions.AllPermissions.Contains(p)))
            {
                return (false, "Geçersiz veya katalogda tanımlı olmayan izin kodu gönderildi.");
            }

            var selectedSet = rawSelected.ToHashSet(StringComparer.Ordinal);

            // Seçilen varsayılan dışı izinleri Permission claim olarak ekle
            foreach (var perm in selectedSet)
            {
                if (!Permissions.DefaultMemberPermissions.Contains(perm))
                {
                    newClaims.Add(new Claim(Permissions.ClaimType, perm));
                }
            }

            // İşaretlenmemiş varsayılan üye izinlerini PermissionDeny claim olarak kaydet
            foreach (var defPerm in Permissions.DefaultMemberPermissions)
            {
                if (!selectedSet.Contains(defPerm))
                {
                    newClaims.Add(new Claim(Permissions.DenyClaimType, defPerm));
                }
            }
        }

        if (newClaims.Count > 0)
        {
            await _userManager.AddClaimsAsync(user, newClaims);
        }

        await _userManager.UpdateSecurityStampAsync(user);
        DivanPrincipalValidator.InvalidateUserStamp(_cache, user.Id);

        var permsSummary = newClaims.Count > 0
            ? string.Join(", ", newClaims.Select(c => c.Value))
            : (normalizedRole == DivanPermissions.RoleSuperAdmin ? "Tam Yetki" : "Standart");

        await _auditLogService.LogAsync(
            category: "UserPermissionsUpdated",
            summary: $"'{user.UserName}' yetkileri güncellendi. Rol: {normalizedRole}, Modüller: {permsSummary}.",
            targetEntityType: "IdentityUser",
            targetEntityId: user.Id,
            logLevel: "Information",
            username: actorUserName,
            component: "UserService",
            ct: ct);

        _logger.LogInformation("[UserService] Kullanıcı yetkileri güncellendi. Target={Target}, Role={Role}, By={Actor}",
            user.UserName, normalizedRole, actorUserName);

        return (true, $"'{user.UserName}' kullanıcısının rol ve modül yetkileri güncellendi.");
    }

    public async Task<(bool success, string message, string? resetCode, string? targetEmail)> GeneratePasswordResetTokenAsync(
        string targetUserId,
        string actorUserId,
        string actorUserName,
        bool actorIsSuperAdmin,
        CancellationToken ct = default)
    {
        var user = await _userManager.FindByIdAsync(targetUserId);
        if (user == null || string.IsNullOrWhiteSpace(user.Email))
            return (false, "Kullanıcı bulunamadı.", null, null);

        var targetIsSuperAdmin = await _userManager.IsInRoleAsync(user, DivanPermissions.RoleSuperAdmin);
        if (targetIsSuperAdmin && !actorIsSuperAdmin)
            return (false, "SuperAdmin hesabı için şifre sıfırlama bağlantısı üretme yetkiniz yok.", null, null);

        var rawToken = await _userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(rawToken));

        // Token kesinlikle loga yazılmaz; yalnızca işlemin özeti AuditLog'a kaydedilir
        await _auditLogService.LogAsync(
            category: "PasswordResetTokenGenerated",
            summary: $"'{user.UserName}' hesabı için tek kullanımlık şifre sıfırlama bağlantısı üretildi.",
            targetEntityType: "IdentityUser",
            targetEntityId: user.Id,
            logLevel: "Warning",
            username: actorUserName,
            component: "UserService",
            ct: ct);

        return (true, "Tek kullanımlık şifre sıfırlama bağlantısı oluşturuldu.", encodedToken, user.Email);
    }

    private async Task EnsureRoleExistsAsync(string roleName)
    {
        if (!await _roleManager.RoleExistsAsync(roleName))
        {
            await _roleManager.CreateAsync(new IdentityRole(roleName));
        }
    }
}
