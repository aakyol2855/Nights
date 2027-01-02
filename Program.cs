using System.Text.Encodings.Web;
using System.Text.Unicode;
using Microsoft.Extensions.WebEncoders;
using System.Globalization;
using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.CookiePolicy;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Nights.Data;
using Nights.Hubs;
using Nights.Infrastructure.Middleware;
using Nights.Infrastructure.Proxy;
using Nights.Infrastructure.Security;
using Nights.Security;
using Nights.Services.Background;
using Nights.Services.Games;
using Nights.Services.Games.Modules;
using Nights.Services.Implementations;
using Nights.Services.Interfaces;
using Nights.Services.Stats;

var builder = WebApplication.CreateBuilder(args);

// 1. Veritabanı (MSSQL / SQL Server) ve Identity (${DBPASS} / ${DB_PASSWORD} ortam değişkeni enjeksiyonu)
var connectionString = ConnectionStringResolver.Resolve(
    builder.Configuration.GetConnectionString("DefaultConnection"));

builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString, sqlOptions =>
    {
        // Container açılışında veya geçici gecikmelerde otomatik yeniden deneme
        sqlOptions.EnableRetryOnFailure(
            maxRetryCount: 5,
            maxRetryDelay: TimeSpan.FromSeconds(5),
            errorNumbersToAdd: null);
    }));

builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddDefaultIdentity<IdentityUser>(options =>
{
    options.SignIn.RequireConfirmedAccount = false;
    options.User.RequireUniqueEmail = true;

    // Brute-Force & Hesap Kilitleme Koruması
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;

    // Güçlendirilmiş Parola Politikası
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequiredUniqueChars = 3;

    // Rol ve kimlik iddialarının tam uyumluluğu
    options.ClaimsIdentity.RoleClaimType = System.Security.Claims.ClaimTypes.Role;
    options.ClaimsIdentity.UserNameClaimType = System.Security.Claims.ClaimTypes.Name;
    options.ClaimsIdentity.UserIdClaimType = System.Security.Claims.ClaimTypes.NameIdentifier;
    options.ClaimsIdentity.SecurityStampClaimType = "AspNet.Identity.SecurityStamp";
})
.AddRoles<IdentityRole>()
.AddClaimsPrincipalFactory<DivanClaimsPrincipalFactory>()
.AddEntityFrameworkStores<ApplicationDbContext>();

// Parola Hashleme İş Faktörü (PBKDF2 210.000 İterasyon - OWASP Standartları)
builder.Services.Configure<PasswordHasherOptions>(options =>
{
    options.IterationCount = 210_000;
});

// Oturum Çerezi ve Anahtar Kalıcılığı (Oturumun yeniden girişe düşmesini engeller)
var dataProtectionKeysDir = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "DataProtection-Keys");
Directory.CreateDirectory(dataProtectionKeysDir);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysDir))
    .SetApplicationName("NightsApp")
    .SetDefaultKeyLifetime(TimeSpan.FromDays(90));

// Güvenlik Damgası (SecurityStamp) Doğrulayıcı - Yetki/Şifre değişiminde aktif oturumları denetler
builder.Services.Configure<SecurityStampValidatorOptions>(options =>
{
    options.ValidationInterval = TimeSpan.FromMinutes(5);
});

// Anti-Forgery (CSRF) Çerez ve Header Güvenliği
builder.Services.AddAntiforgery(options =>
{
    options.Cookie.Name = ".Nights.Antiforgery";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.HeaderName = "RequestVerificationToken";
    options.SuppressXFrameOptionsHeader = false;
});

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Cookie.Name = ".Nights.Auth";
    options.Cookie.HttpOnly = true;
    options.Cookie.Path = "/";
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.IsEssential = true;
    options.ExpireTimeSpan = TimeSpan.FromDays(14);
    options.SlidingExpiration = true;
    options.LoginPath = "/Identity/Account/Login";
    options.LogoutPath = "/Identity/Account/Logout";
    options.AccessDeniedPath = "/Identity/Account/AccessDenied";
    options.ReturnUrlParameter = "returnUrl";
    options.Events.OnValidatePrincipal = DivanPrincipalValidator.ValidateAsync;
});

builder.Services.Configure<CookieTempDataProviderOptions>(options =>
{
    options.Cookie.Name = ".Nights.TempData";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.IsEssential = true;
});

builder.Services.Configure<CookiePolicyOptions>(options =>
{
    options.MinimumSameSitePolicy = SameSiteMode.Lax;
    options.HttpOnly = HttpOnlyPolicy.Always;
    options.Secure = CookieSecurePolicy.SameAsRequest;
});

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
});

// 2. Gerçek Ziyaretçi IP & HTTPS Protokol Okuyucu (SEC-03: Yalnızca yerel 127.0.0.1 / ::1 proxy güvenilirdir)
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    if (!options.KnownProxies.Contains(IPAddress.Loopback))
    {
        options.KnownProxies.Add(IPAddress.Loopback);
    }
    if (!options.KnownProxies.Contains(IPAddress.IPv6Loopback))
    {
        options.KnownProxies.Add(IPAddress.IPv6Loopback);
    }
});

// 3. İş Servisleri (DI) & Cloudflare Turnstile HTTP İstemcisi
builder.Services.AddHttpContextAccessor();
builder.Services.AddHttpClient<ITurnstileService, TurnstileService>();
builder.Services.AddScoped<IImageService, ImageService>();
builder.Services.AddSingleton<Nights.Infrastructure.SiteImages>();
builder.Services.AddScoped<IMemoryService, MemoryService>();
builder.Services.AddScoped<IProjectService, ProjectService>();
builder.Services.AddScoped<INoteService, NoteService>();
builder.Services.AddScoped<ITasniflowService, TasniflowService>();
builder.Services.AddScoped<IPermissionManagementService, PermissionManagementService>();
builder.Services.AddScoped<ISystemHealthService, SystemHealthService>();
builder.Services.AddScoped<ISettingService, SettingService>();
builder.Services.AddScoped<ISeoService, SeoService>();
builder.Services.AddScoped<IFlashcardService, FlashcardService>();
builder.Services.AddScoped<LanguageLevelService>();
builder.Services.AddScoped<LanguageTestService>();
builder.Services.AddScoped<LanguageCardPackageService>();
builder.Services.AddSingleton<CardPackageUploads>();
builder.Services.AddSingleton<DemoImageUploads>();
builder.Services.AddScoped<MedicalCardService>();
builder.Services.AddScoped<MedicalCardPackageService>();
builder.Services.AddScoped<IArticleNoteService, ArticleNoteService>();
builder.Services.AddScoped<HelpfulVoteService>();
builder.Services.AddSingleton<HelpfulVoteLimiter>();
builder.Services.AddScoped<IDailyPuzzleService, DailyPuzzleService>();

// 3a. Sistem Denetim Günlüğü, Çöp Kutusu (Soft-Delete) ve Veri Bakım Servisleri
builder.Services.AddSingleton<IAuditLogService, AuditLogService>();
builder.Services.AddScoped<ITrashService, TrashService>();
builder.Services.AddScoped<IMaintenanceService, MaintenanceService>();
builder.Services.AddHostedService<DivanTrashPurgeWorker>();

// Ziyaret sayacı (IP saklamaz), iletişim kutusu, site içi arama ve hesap işlemleri
builder.Services.AddSingleton<VisitCounter>();
builder.Services.AddHostedService<VisitStatsFlushWorker>();
builder.Services.AddSingleton(new ServerInfoReader());
builder.Services.AddScoped<ISearchService, SearchService>();
builder.Services.AddScoped<IAdminOverviewService, AdminOverviewService>();
builder.Services.AddScoped<IAccountDataService, AccountDataService>();

// 3b. Docker On-Demand Demo Orkestrasyonu, Tek Seferlik İzole Demo DB, 15 Dk Otomatik Uyku & YARP Reverse Proxy
builder.Services.AddSingleton<IDemoDatabaseProvisioner, DemoDatabaseProvisioner>();
builder.Services.AddSingleton<IDockerOrchestratorService, DockerOrchestratorService>();
builder.Services.AddHostedService<DemoCleanupHostedService>();
builder.Services.AddHttpForwarder();

// 3c. Modüler Oyunhane (Tak-Çıkar IGameModule, Sudoku, Mübareze, Tabu, Vampir Köylü & Dinamik Puanlama)
builder.Services.AddSingleton<HubThrottleFilter>();
builder.Services.AddSignalR(options => options.AddFilter<HubThrottleFilter>());
builder.Services.AddSingleton<IGameModule, SudokuGameModule>();
builder.Services.AddSingleton<IGameModule, MubarezeGameModule>();
builder.Services.AddSingleton<IGameModule, TabooGameModule>();
builder.Services.AddSingleton<IGameModule, VampireGameModule>();
builder.Services.AddSingleton<IGameModule, MinareMysticaGameModule>();
builder.Services.AddSingleton<IGameModule, RunewardGameModule>();
builder.Services.AddSingleton<IGameRegistryService, GameRegistryService>();
builder.Services.AddScoped<IGameSettingService, GameSettingService>();
builder.Services.AddScoped<IGameScoreService, GameScoreService>();
builder.Services.AddScoped<ISeasonBadgeService, SeasonBadgeService>();
builder.Services.AddScoped<IMubarezePvpService, MubarezePvpService>();
builder.Services.AddScoped<ITabooService, TabooService>();
builder.Services.AddScoped<IDailySudokuService, DailySudokuService>();
builder.Services.AddScoped<IProfileService, ProfileService>();
builder.Services.AddSingleton<ISudokuArenaService, SudokuArenaService>();
builder.Services.AddSingleton<GameRoomHub>();
builder.Services.AddSingleton<GuestNickService>();
builder.Services.AddSingleton<OpenChallengeBoard>();
builder.Services.AddScoped<GameProgressService>();

builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.Cookie.Name = ".Nights.GuestSession";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    options.Cookie.IsEssential = true;
    options.IdleTimeout = TimeSpan.FromHours(4);
});

// 4. Performans: In-Memory Caching ve Sıkıştırma (Brotli & Gzip)
builder.Services.AddMemoryCache();
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});

// 5. Rate Limiter (Public Upload & Authentication Brute-Force Güvenliği)
builder.Services.AddRateLimiter(options =>
{
    options.AddPolicy("upload-policy", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 2,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Giriş ve Kayıt sayfaları için IP tabanlı Brute-Force / Credential Stuffing koruması
    options.AddPolicy("auth-policy", httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous-auth",
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 2,
                QueueLimit = 0
            }));

    // Canlı Demo başlatma istekleri için IP tabanlı rate-limit (dakikada max 5 deneme)
    options.AddPolicy("demo-start-policy", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous-demo",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 5,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Oyunhane skor gönderimi için IP tabanlı anti-spam rate-limit (dakikada max 12 gönderim)
    options.AddPolicy("game-score-policy", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous-game",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 12,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Oyun ilerlemesini hesaba kaydetme: maç başına bir okuma ve bir yazma
    options.AddPolicy("game-progress-policy", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous-progress",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 40,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Mübareze sıra tabanlı PvP hamle ve davet rate-limit (dakikada max 30 işlem)
    options.AddPolicy("pvp-move-policy", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous-pvp",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

    // Yorum ve iletişim formu: üyede hesap, misafirde adres başına
    options.AddPolicy("comment-policy", httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: ClientKey(httpContext),
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 6,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 3,
                QueueLimit = 0
            }));

    // Diğer kayıt işlemleri (not, görev, profil)
    options.AddPolicy("write-policy", httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: ClientKey(httpContext),
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 60,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 3,
                QueueLimit = 0
            }));

    // Tasniflow her tıklamayı kaydeder; hızlı çalışan birini engellemeyecek kadar geniş
    options.AddPolicy("tasniflow-policy", httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: ClientKey(httpContext),
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 240,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6,
                QueueLimit = 0
            }));

    // Tüm dinamik istekler için üst sınır; statik dosyalar buraya gelmeden sunulur
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(httpContext =>
        RateLimitPartition.GetSlidingWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "anonymous-global",
            factory: _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit = 600,
                Window = TimeSpan.FromMinutes(1),
                SegmentsPerWindow = 6,
                QueueLimit = 0
            }));

    static string ClientKey(HttpContext httpContext) =>
        httpContext.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value
        ?? httpContext.Connection.RemoteIpAddress?.ToString()
        ?? "anonymous";

    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (rejected, ct) =>
    {
        // Formlar yanıtı JSON olarak okuyor; boş gövde "bilinmeyen hata"ya dönüşüyordu
        var request = rejected.HttpContext.Request;
        var isPageForm = request.Headers.Accept.ToString().Contains("text/html");
        if (!HttpMethods.IsGet(request.Method) && !isPageForm)
        {
            await rejected.HttpContext.Response.WriteAsJsonAsync(new
            {
                success = false,
                message = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "en"
                    ? "Too many requests, please wait a moment."
                    : "Çok hızlı işlem yaptınız, lütfen biraz bekleyin."
            }, ct);
        }
    };
});

// Türkçe harfler &#x131; gibi kodlanmasın: sayfalar küçülür, kaynak okunur kalır (<, >, &, tırnak yine kaçışlı)
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));

// 6. Çok Dilli Altyapı (Localization: tr-TR & en-US) ve MVC Controller & Views
builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");

var supportedCultures = new[] { new CultureInfo("tr-TR"), new CultureInfo("en-US") };
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    options.DefaultRequestCulture = new RequestCulture("tr-TR");
    options.SupportedCultures = supportedCultures;
    options.SupportedUICultures = supportedCultures;
    options.RequestCultureProviders = new List<IRequestCultureProvider>
    {
        new CookieRequestCultureProvider(),
        new QueryStringRequestCultureProvider()
    };
});

builder.Services.AddAuthorization(DivanPermissions.ConfigurePolicies);
builder.Services.AddSingleton<IAuthorizationPolicyProvider, PermissionPolicyProvider>();
builder.Services.AddSingleton<IAuthorizationHandler, PermissionAuthorizationHandler>();

builder.Services.AddControllersWithViews(options =>
{
    options.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
})
.AddViewLocalization(LanguageViewLocationExpanderFormat.Suffix)
.AddDataAnnotationsLocalization(options => options.DataAnnotationLocalizerProvider = (_, factory) => factory.Create(typeof(Nights.SharedResource)));

builder.Services.AddRazorPages()
    .AddViewLocalization(LanguageViewLocationExpanderFormat.Suffix)
    .AddDataAnnotationsLocalization();

// Sitenin kendi görünümü olan kimlik sayfaları
var identityPages = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
{
    "Login", "LoginWith2fa", "Logout", "Register",
    "ForgotPassword", "ResetPassword", "Lockout", "AccessDenied"
};

var app = builder.Build();

// 7. Veritabanı Migrasyon ve Seeding (Admin hesabı, örnek DİTİB projesi)
try
{
    await DbSeeder.SeedAsync(app.Services);
}
catch (Exception ex)
{
    app.Logger.LogError(ex, "Veritabanı başlatılırken hata oluştu.");
}

app.UseForwardedHeaders();

// Gövdesiz kalan 403/404/429/503 yanıtlarını temalı sayfaya çevirir. Admin IP filtresinden önce durur ki
// dışarıdan bakan biri gizli yönetim adresini sıradan bir "bulunamadı" sayfasından ayırt edemesin.
app.UseWhen(
    context => !context.Request.Path.StartsWithSegments("/api") &&
               !context.Request.Path.StartsWithSegments("/hubs") &&
               !context.Request.Path.StartsWithSegments("/live-demo") &&
               !Path.HasExtension(context.Request.Path.Value),
    branch => branch.UseStatusCodePagesWithReExecute("/hata/{0}"));

// 8. Zero-Trust Tailscale IP Whitelisting Middleware
// Yalnızca 100.64.0.0/10 ve Localhost üzerinden Admin alanına erişilebilir
app.UseMiddleware<TailscaleAdminIpFilterMiddleware>();

// 8b. Canlı Demo Alt Yol (Subpath) Yönlendirme Middleware'i
// Demo iframe içinden gelen kök-göreli CSS/JS/Form isteklerini UseStaticFiles'tan önce /live-demo/{slug}/ altına yönlendirir
app.UseLiveDemoSubpathRouting();

// 8c. Eski adresler yeni küçük harfli Türkçe adreslere kalıcı olarak yönlenir
app.UseMiddleware<LegacyUrlMiddleware>();

// 9. Strict Güvenlik Header'ları (CSP, Nosniff, Frame-Options, Permissions-Policy, COOP/CORP)
app.Use(async (context, next) =>
{
    var isLiveDemoProxy = context.Request.Path.StartsWithSegments("/live-demo", StringComparison.OrdinalIgnoreCase);

    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["X-Permitted-Cross-Domain-Policies"] = "none";
    context.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=(), usb=()";
    context.Response.Headers["Cross-Origin-Opener-Policy"] = "same-origin";
    context.Response.Headers["Cross-Origin-Resource-Policy"] = "same-origin";

    if (!isLiveDemoProxy)
    {
        context.Response.Headers["X-Frame-Options"] = "SAMEORIGIN";
        // Runeward'ın resim çözücüsü WebAssembly ile çalışır; bu izinler yalnızca oyunun kendi sayfasına verilir
        var isRuneward = context.Request.Path.StartsWithSegments("/games/runeward");
        var gameScripts = isRuneward ? "'wasm-unsafe-eval' " : string.Empty;
        // Sesleri de sayfanın kendi oluşturduğu blob adreslerinden çalar
        var gameBlobs = isRuneward ? " blob:; media-src 'self' blob:" : string.Empty;
        context.Response.Headers["Content-Security-Policy"] =
            "default-src 'self'; " +
            $"connect-src 'self' ws: wss:{gameBlobs}; " +
            "base-uri 'self'; " +
            "form-action 'self'; " +
            "frame-ancestors 'self'; " +
            "object-src 'none'; " +
            $"script-src 'self' {gameScripts}https://challenges.cloudflare.com; " +
            "frame-src 'self' https://challenges.cloudflare.com; " +
            "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
            "img-src 'self' data: https:; " +
            "font-src 'self' data: https://fonts.gstatic.com;";
    }
    await next();
});

// 10. Pipeline Yapılandırması
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseResponseCompression();

// Statik Dosyalar: Görseller/Fontlar için 30 gün immutable, CSS/JS için 7 gün tarayıcı önbelleği
var contentTypes = new Microsoft.AspNetCore.StaticFiles.FileExtensionContentTypeProvider();
// Runeward'ın yazı tipi, dil ve gölgelendirici dosyaları
contentTypes.Mappings[".fnt"] = contentTypes.Mappings[".properties"] = contentTypes.Mappings[".glsl"] = "text/plain";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypes,
    OnPrepareResponse = ctx =>
    {
        var ext = Path.GetExtension(ctx.File.Name);
        var isLongLivedMedia =
            ext.Equals(".webp", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".svg", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".ico", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".woff2", StringComparison.OrdinalIgnoreCase);

        // Derlenmiş oyun: adında özet olan dosyalar hiç değişmez, diğerleri güncellemeden sonra yenilenmeli
        if (ctx.Context.Request.Path.StartsWithSegments("/games/minare-mystica", out var gameFile))
        {
            if (gameFile.StartsWithSegments("/bundle"))
            {
                ctx.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable";
                return;
            }
            if (ext is ".html" or ".json")
            {
                ctx.Context.Response.Headers.CacheControl = "no-cache";
                return;
            }
        }

        if (ctx.Context.Request.Path.StartsWithSegments("/games/runeward", out var runewardFile))
        {
            ctx.Context.Response.Headers.CacheControl = runewardFile.Value!.StartsWith("/b-", StringComparison.Ordinal)
                ? "public, max-age=31536000, immutable"
                : "no-cache";
            return;
        }

        ctx.Context.Response.Headers.CacheControl = isLongLivedMedia
            ? "public, max-age=2592000, immutable"
            : "public, max-age=604800";
    }
});

// Kimlik kütüphanesinin temasız hazır sayfaları kapalıdır; karşılıkları /Hesabim altındadır
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/Identity/Account", out var page) &&
        !identityPages.Contains(page.Value?.Trim('/') ?? string.Empty))
    {
        context.Response.Redirect("/Hesabim");
        return;
    }
    await next();
});

app.UseWebSockets();
app.UseRouting();
app.UseCookiePolicy();
app.UseRequestLocalization();
app.UseSession();

app.UseAuthentication();
app.UseRateLimiter();
app.UseMiddleware<VisitStatsMiddleware>();
app.UseMiddleware<MaintenanceModeMiddleware>();
app.UseAuthorization();

// /Identity/Home veya ambient routing hatalı çağrılarını ana sayfaya yönlendir
app.MapGet("/Identity/Home", () => Results.Redirect("/"));
app.MapGet("/Identity/Home/{*path}", () => Results.Redirect("/"));

// Yükleme göstergesi takılan bir yüklemede sitenin ayakta olup olmadığını buradan anlar
app.MapGet("/durum", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.NoContent();
});

// 10b. YARP Dinamik Canlı Demo Reverse Proxy (/live-demo/{slug}/)
app.MapLiveDemoProxy();

// Attribute-routed API Controller'ları (/api/games, /api/demos, /api/health-stats)
app.MapControllers();

// SignalR Gerçek Zamanlı Oyun Odaları (Sudoku 1v1, Tabu, Vampir Köylü)
app.MapHub<SudokuDuelHub>("/hubs/sudoku-duel");
app.MapHub<TabooHub>("/hubs/tabu");
app.MapHub<VampireHub>("/hubs/vampir-koylu");

// Minare-Mystica odaları (SignalR'sız, hafif WebSocket)
app.Map("/api/games/ws", (HttpContext context, GameRoomHub hub) => hub.AcceptAsync(context));

// 11. Gizli Admin Rotası (/yonetim-x9k2m)
app.MapAreaControllerRoute(
    name: "secret_admin_area",
    areaName: "Admin",
    pattern: $"{TailscaleAdminIpFilterMiddleware.SecretAdminPrefix.TrimStart('/')}/{{controller=Dashboard}}/{{action=Index}}/{{id?}}");

// Geriye dönük uyumluluk için standart /Admin rotası (Tailscale middleware arkasında korumalıdır)
app.MapAreaControllerRoute(
    name: "admin_area",
    areaName: "Admin",
    pattern: "Admin/{controller=Dashboard}/{action=Index}/{id?}");

// Varsayılan Public Route
app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.MapRazorPages();

app.Run();
