using System.Security.Claims;
using Nights.Infrastructure.Security;

namespace Nights.Security;

/// <summary>
/// DİVAN Evrensel İzin Bazlı Yetkilendirme (Permission-Based Authorization) Sabit Kataloğu.
/// Tüm Controller, Razor Page ve UI görünürlük kontrolleri bu sabitler üzerinden yürütülür.
/// </summary>
public static class Permissions
{
    public const string Prefix = "Permissions.";
    public const string ClaimType = "Permission";
    public const string DenyClaimType = "PermissionDeny";

    public static class Notlar
    {
        public const string Read = "Permissions.Notlar.Read";
        public const string Write = "Permissions.Notlar.Write";
        public const string Delete = "Permissions.Notlar.Delete";
    }

    public static class Sohbetler
    {
        public const string Show = "Permissions.Sohbetler.Show";
        public const string Write = "Permissions.Sohbetler.Write";
        public const string Comment = "Permissions.Sohbetler.Comment";
        public const string Moderate = "Permissions.Sohbetler.Moderate";
    }

    public static class Hatiralar
    {
        public const string Show = "Permissions.Hatiralar.Show";
        public const string Submit = "Permissions.Hatiralar.Submit";
        public const string Comment = "Permissions.Hatiralar.Comment";
        public const string Moderate = "Permissions.Hatiralar.Moderate";
    }

    public static class Tasniflow
    {
        public const string Access = "Permissions.Tasniflow.Access";
        public const string Manage = "Permissions.Tasniflow.Manage";
    }

    public static class DilKartlari
    {
        public const string Show = "Permissions.DilKartlari.Show";
        public const string Manage = "Permissions.DilKartlari.Manage";
    }

    /// <summary>Üyelere kendiliğinden açık değildir; yönetici kişi kişi verir.</summary>
    public static class TipKartlari
    {
        public const string Show = "Permissions.TipKartlari.Show";
        public const string Manage = "Permissions.TipKartlari.Manage";
    }

    public static class Projeler
    {
        public const string Show = "Permissions.Projeler.Show";
        public const string Manage = "Permissions.Projeler.Manage";
        public const string DemoStart = "Permissions.Projeler.DemoStart";
    }

    public static class Oyunhane
    {
        public const string Play = "Permissions.Oyunhane.Play";
        public const string Manage = "Permissions.Oyunhane.Manage";
    }

    public static class Admin
    {
        public const string Access = "Permissions.Admin.Access";
        public const string Read = "Permissions.Admin.Read";
        public const string Write = "Permissions.Admin.Write";
        public const string UsersManage = "Permissions.Admin.UsersManage";
        public const string Maintenance = "Permissions.Admin.Maintenance";
    }

    /// <summary>
    /// Giriş yapmış standart bir üyenin varsayılan olarak sahip olduğu izinler.
    /// (Admin tarafından kullanıcı bazında açıkça engellenmedikçe geçerlidir.)
    /// </summary>
    public static readonly HashSet<string> DefaultMemberPermissions = new(StringComparer.Ordinal)
    {
        Sohbetler.Show,
        Sohbetler.Comment,
        Hatiralar.Show,
        Hatiralar.Submit,
        Hatiralar.Comment,
        Tasniflow.Access,
        DilKartlari.Show,
        Projeler.Show,
        Projeler.DemoStart,
        Oyunhane.Play
    };

    public sealed record PermissionItem(string Code, string Label, string Description = "")
    {
        public string ShortKey => Code.StartsWith(Prefix, StringComparison.Ordinal)
            ? Code[Prefix.Length..]
            : Code;
    }

    public sealed record PermissionGroup(string Key, string Title, string Icon, IReadOnlyList<PermissionItem> Items);

    public static readonly IReadOnlyList<PermissionGroup> GroupedCatalog =
    [
        new("Notlar", "Not Defteri", "📓",
        [
            new(Notlar.Read, "Okuma", "Özel ve yarı-özel not defteri kayıtlarını görüntüleyebilir"),
            new(Notlar.Write, "Yazma / Düzenleme", "Yeni özel/genel not oluşturabilir ve düzenleyebilir"),
            new(Notlar.Delete, "Silme", "Not kayıtlarını çöp kutusuna taşıyabilir veya silebilir")
        ]),
        new("Sohbetler", "Sohbetler (Yazılar)", "📖",
        [
            new(Sohbetler.Show, "Görüntüleme", "Sohbetler vitrinini görüntüleyebilir"),
            new(Sohbetler.Write, "Yazı Ekleme", "Yeni sohbet ve okuma köşesi yazısı kaleme alabilir"),
            new(Sohbetler.Comment, "Yorum Yapma", "Sohbet ve not kayıtlarına yorum bırakabilir"),
            new(Sohbetler.Moderate, "Moderasyon", "Sohbet, yazı ve not yorumlarını onaylayabilir veya silebilir")
        ]),
        new("Hatiralar", "Hatıralar", "📷",
        [
            new(Hatiralar.Show, "Görüntüleme", "Hatıra galerisini ve onaylı fotoğrafları inceleyebilir"),
            new(Hatiralar.Submit, "Hatıra Gönderme", "Galeriye yeni fotoğraf ve hatıra kaydı yükleyebilir"),
            new(Hatiralar.Comment, "Yorum Yapma", "Yayınlanan hatıralara yorum bırakabilir"),
            new(Hatiralar.Moderate, "Onay / Moderasyon", "Bekleyen anıları ve yorumları onaylayabilir veya kaldırabilir")
        ]),
        new("Tasniflow", "Tasniflow", "✅",
        [
            new(Tasniflow.Access, "Erişim", "Tasniflow kişisel görev ve pano çalışma alanını kullanabilir"),
            new(Tasniflow.Manage, "Gelişmiş Yönetim", "Tasniflow panolarında gelişmiş yönetim işlemleri yapabilir")
        ]),
        new("DilKartlari", "Dil Kartları", "🌍",
        [
            new(DilKartlari.Show, "Görüntüleme", "Dil kartları destelerini görüntüleyip çalışabilir"),
            new(DilKartlari.Manage, "Yönetim", "Dil ve kelime kartı destelerini oluşturup düzenleyebilir")
        ]),
        new("TipKartlari", "Tıp Kartları", "🩺",
        [
            new(TipKartlari.Show, "Çalışma", "Tıp kartlarını görüp çalışabilir, hata bildirebilir"),
            new(TipKartlari.Manage, "Yönetim", "Kart paketi yükleyebilir, paketleri ve kartları kapatıp silebilir")
        ]),
        new("Projeler", "Projeler", "💻",
        [
            new(Projeler.Show, "Görüntüleme", "Projeler vitrinini ve teknik rehberleri inceleyebilir"),
            new(Projeler.DemoStart, "Canlı Demo Başlatma", "İsteğe bağlı izole container demolarını başlatabilir"),
            new(Projeler.Manage, "Proje Yönetimi", "Proje kayıtlarını ve Docker demo yapılandırmalarını yönetebilir")
        ]),
        new("Oyunhane", "Oyunhane", "🎮",
        [
            new(Oyunhane.Play, "Oynama", "Oyunhane modüllerini oynayıp liderlik tablosuna girebilir"),
            new(Oyunhane.Manage, "Oyun Yönetimi", "Oyun ayarlarını, bulmacaları ve Tabu kartlarını yönetebilir")
        ]),
        new("Admin", "Yönetim Paneli", "🛡️",
        [
            new(Admin.Access, "Panele Erişim", "Yönetim paneli arayüzüne giriş yapabilir"),
            new(Admin.Read, "Veri Okuma", "Özet istatistikleri ve sistem günlüğü kayıtlarını okuyabilir"),
            new(Admin.Write, "İçerik Düzenleme", "Proje, dil kartı, oyun, bulmaca ve çöp kutusunu yönetebilir"),
            new(Admin.UsersManage, "Kullanıcı & Yetki Yönetimi", "Kullanıcı rollerini ve granüler yetki matrisini yönetebilir"),
            new(Admin.Maintenance, "Sistem Bakımı", "Veri bakım araçlarını, önbelleği ve genel ayarları yönetebilir")
        ])
    ];

    public static readonly HashSet<string> AllPermissions = GroupedCatalog
        .SelectMany(g => g.Items)
        .Select(i => i.Code)
        .ToHashSet(StringComparer.Ordinal);

    /// <summary>
    /// Hazır Rol Şablonları (Tek Tıkla Doldurma Kataloğu).
    /// </summary>
    public sealed record RoleTemplateDefinition(
        string Key,
        string Title,
        string Description,
        string RoleMode,
        IReadOnlyList<string> Permissions);

    public static readonly IReadOnlyList<RoleTemplateDefinition> RoleTemplates =
    [
        new(
            "Admin",
            "Tam Yönetici (Admin)",
            "Tüm yönetim ve içerik modüllerine tam erişim sağlar.",
            "Admin",
            AllPermissions.ToList()),
        new(
            "Moderator",
            "İçerik Moderatörü",
            "Yönetim paneline girerek anı, sohbet ve yorum moderasyonu yapabilir.",
            "Custom",
            [
                Admin.Access,
                Admin.Read,
                Hatiralar.Moderate,
                Sohbetler.Moderate
            ]),
        new(
            "Contributor",
            "Aile / Yazar Katkıcısı",
            "Not defteri ve sohbet yazısı ekleyebilir, hatıra ve Tasniflow modüllerini kullanabilir.",
            "Custom",
            [
                Notlar.Read,
                Notlar.Write,
                Sohbetler.Show,
                Sohbetler.Write,
                Sohbetler.Comment,
                Hatiralar.Show,
                Hatiralar.Submit,
                Hatiralar.Comment,
                Hatiralar.Moderate,
                Tasniflow.Access
            ]),
        new(
            "Member",
            "Standart Üye",
            "Genel ziyaretçi ve üye etkileşim izinlerini (yorum, oyun, dil kartı, Tasniflow) içerir.",
            "Custom",
            [
                Sohbetler.Show,
                Sohbetler.Comment,
                Hatiralar.Show,
                Hatiralar.Submit,
                Hatiralar.Comment,
                Tasniflow.Access,
                Oyunhane.Play,
                DilKartlari.Show,
                Projeler.Show
            ])
    ];

    /// <summary>
    /// Kullanıcının belirtilen izne sahip olup olmadığını kontrol eder.
    /// Hem PermissionAuthorizationHandler hem de Razor View UI görünürlük kararları bu tek metodu kullanır.
    /// Tasarım Kuralı:
    /// - SuperAdmin kurucu hesabı kilitlenemez; tüm izinlere daima sahiptir.
    /// - Açıkça tanımlanmış PermissionDeny claim'i, Admin rolü dahil tüm diğer izin kaynaklarından önce gelir.
    /// </summary>
    public static bool HasPermission(ClaimsPrincipal? user, string permission)
    {
        if (string.IsNullOrWhiteSpace(permission))
            return false;

        if (user?.Identity?.IsAuthenticated != true)
            return false;

        // 1. Kurucu SuperAdmin rolü kilitlenemez; tüm Permissions.* yetkilerine daima sahiptir.
        if (user.IsInRole(DivanPermissions.RoleSuperAdmin))
            return true;

        // 2. Açıkça reddedilmiş (PermissionDeny) bir izin varsa Admin rolünde dahi öncelikle engelle.
        if (user.HasClaim(DenyClaimType, permission))
            return false;

        // 3. Admin rolü (açıkça PermissionDeny ile kısıtlanmamış) tüm sistem izinlerine sahiptir.
        if (user.IsInRole(DivanPermissions.RoleAdmin))
            return true;

        // 4. Kullanıcıda doğrudan Permission claim'i tanımlıysa izin ver.
        if (user.HasClaim(ClaimType, permission))
            return true;

        // 5. Geriye dönük uyumluluk: Eski divan_perm claim'leri ve JournalWriter / NoteContributor rolleri.
        if (HasLegacyMappedPermission(user, permission))
            return true;

        // "İçerik Düzenleme" yetkisi modül yönetimini kapsar; modül yetkisi tek başına da yeterlidir.
        if (permission is Projeler.Manage or DilKartlari.Manage or TipKartlari.Manage or Oyunhane.Manage && HasPermission(user, Admin.Write))
            return true;

        // 6. Standart giriş yapmış üye varsayılan izinleri.
        return DefaultMemberPermissions.Contains(permission);
    }

    private static bool HasLegacyMappedPermission(ClaimsPrincipal user, string permission)
    {
        if (permission is Notlar.Read or Notlar.Write &&
            (user.IsInRole(DivanPermissions.RoleJournalWriter) ||
             user.IsInRole(DivanPermissions.RoleLegacyNoteContributor) ||
             user.HasClaim(DivanPermissions.ClaimType, DivanPermissions.CanAccessJournal)))
        {
            return true;
        }

        if (user.HasClaim(DivanPermissions.ClaimType, DivanPermissions.CanManageUsers) &&
            permission is Admin.Access or Admin.Read or Admin.UsersManage)
        {
            return true;
        }

        if (user.HasClaim(DivanPermissions.ClaimType, DivanPermissions.CanManageGamesAndSettings) &&
            permission is Admin.Access or Admin.Read or Admin.Maintenance or Oyunhane.Manage)
        {
            return true;
        }

        if (user.HasClaim(DivanPermissions.ClaimType, DivanPermissions.CanManageContent) &&
            permission is Admin.Access or Admin.Read or Admin.Write or Hatiralar.Moderate or Sohbetler.Moderate or Projeler.Manage or DilKartlari.Manage or TipKartlari.Manage)
        {
            return true;
        }

        return false;
    }
}
