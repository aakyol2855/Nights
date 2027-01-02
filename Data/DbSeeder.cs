using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Nights.Models.Entities;

namespace Nights.Data;

public static class DbSeeder
{
    private static string? MapLegacyImagePath(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return url;
        return url.Trim() switch
        {
            "/images/tugra.png" => "/images/brand/tugra.png",
            "/images/tugra.webp" => "/images/brand/tugra.webp",
            "/images/besmele.webp" => "/images/brand/besmele.webp",
            "/images/divan-hero-bg.jpg" or "/images/divan-hero-bg.webp" => "/images/brand/hero-bg.webp",
            var u => u
        };
    }

    public static async Task SeedAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<IdentityUser>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<ApplicationDbContext>>();

        try
        {
            await context.Database.MigrateAsync();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[DbSeeder] Veritabanı migration uygulanırken hata/uyarı oluştu. Devam ediliyor.");
        }

        // ---- Görsel Yolu Standardizasyonu (wwwroot/images modüler yapı) ----
        try
        {
            // Eski avatar anahtarları: "avatar-xxx" → "xxx" (/images/avatars/xxx.webp); "avatar-korsan" → "levent"
            var legacyProfiles = await context.UserProfiles
                .Where(p => p.AvatarKey.StartsWith("avatar-"))
                .ToListAsync();
            foreach (var p in legacyProfiles)
            {
                var key = p.AvatarKey["avatar-".Length..];
                p.AvatarKey = key == "korsan" ? "levent" : key;
            }

            // Eski site ayarı görsel yolları
            var settings = await context.SiteSettings.ToListAsync();
            foreach (var s in settings)
            {
                s.CustomLogoUrl = MapLegacyImagePath(s.CustomLogoUrl);
                s.DarkBackgroundImageUrl = MapLegacyImagePath(s.DarkBackgroundImageUrl);
                s.LightBackgroundImageUrl = MapLegacyImagePath(s.LightBackgroundImageUrl);
            }

            if (context.ChangeTracker.HasChanges())
            {
                await context.SaveChangesAsync();
                logger.LogInformation("[DbSeeder] Eski görsel yolları /images/avatars ve /images/brand yapısına güncellendi.");
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "[DbSeeder] Eski görsel yolları güncellenirken hata oluştu. Devam ediliyor.");
        }

        // ---- Rol Seeding ----
        var roles = new[] { "SuperAdmin", "Admin", "JournalWriter", "NoteContributor" };
        foreach (var role in roles)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                var result = await roleManager.CreateAsync(new IdentityRole(role));
                if (result.Succeeded)
                    logger.LogInformation("[DbSeeder] '{Role}' rolü oluşturuldu.", role);
                else
                    logger.LogError("[DbSeeder] '{Role}' rolü oluşturulamadı: {Errors}",
                        role, string.Join(", ", result.Errors.Select(e => e.Description)));
            }
        }

        // ---- SuperAdmin Kullanıcı Seeding (SEC-01: Sabit parola yok; yalnızca sistemde hiç SuperAdmin yoksa çalışır) ----
        var existingSuperAdmins = await userManager.GetUsersInRoleAsync("SuperAdmin");
        if (existingSuperAdmins.Count == 0)
        {
            var envEmail = Environment.GetEnvironmentVariable("NIGHTS_BOOTSTRAP_ADMIN_EMAIL")?.Trim();
            var envPassword = Environment.GetEnvironmentVariable("NIGHTS_BOOTSTRAP_ADMIN_PASSWORD");

            var bootstrapEmail = !string.IsNullOrWhiteSpace(envEmail) ? envEmail : "admin@nights.local";
            var existingBootstrapUser = await userManager.FindByEmailAsync(bootstrapEmail);

            if (existingBootstrapUser != null)
            {
                await userManager.AddToRoleAsync(existingBootstrapUser, "SuperAdmin");
                if (!await userManager.IsInRoleAsync(existingBootstrapUser, "Admin"))
                {
                    await userManager.AddToRoleAsync(existingBootstrapUser, "Admin");
                }
                logger.LogInformation("[DbSeeder] Sistemde SuperAdmin bulunmadığından mevcut '{Email}' hesabına SuperAdmin rolü atandı.", bootstrapEmail);
            }
            else
            {
                var isGeneratedPassword = string.IsNullOrWhiteSpace(envPassword);
                var bootstrapPassword = isGeneratedPassword
                    ? GenerateCryptographicPassword(24)
                    : envPassword!;

                var bootstrapUser = new IdentityUser
                {
                    UserName = bootstrapEmail,
                    Email = bootstrapEmail,
                    EmailConfirmed = true
                };

                var createResult = await userManager.CreateAsync(bootstrapUser, bootstrapPassword);
                if (createResult.Succeeded)
                {
                    await userManager.AddToRoleAsync(bootstrapUser, "SuperAdmin");
                    await userManager.AddToRoleAsync(bootstrapUser, "Admin");

                    if (isGeneratedPassword)
                    {
                        logger.LogWarning(
                            "[DbSeeder] Sistemde hiç SuperAdmin bulunamadı ve NIGHTS_BOOTSTRAP_ADMIN_PASSWORD tanımlı değil. " +
                            "Başlangıç SuperAdmin hesabı oluşturuldu -> E-posta: {Email} | Tek Seferlik Parola: {Password} " +
                            "(Bu parola yalnızca bir kez yazdırılır; ilk girişte derhal değiştiriniz!)",
                            bootstrapEmail,
                            bootstrapPassword);
                    }
                    else
                    {
                        logger.LogInformation(
                            "[DbSeeder] Başlangıç SuperAdmin hesabı ortam değişkenleri üzerinden oluşturuldu: {Email}",
                            bootstrapEmail);
                    }
                }
                else
                {
                    logger.LogError("[DbSeeder] Başlangıç SuperAdmin kullanıcısı oluşturulamadı: {Errors}",
                        string.Join(", ", createResult.Errors.Select(e => e.Description)));
                }
            }
        }

        // ---- Örnek Proje Seeding (Sadece boşsa) ----
        if (!await context.Projects.AnyAsync())
        {
            context.Projects.Add(new Project
            {
                Title = "DİTİB Yönetim Sistemi",
                Summary = "Dernek üye yönetimi, görevlendirme ve raporlama platformu.",
                Description = "ASP.NET Core 10 MVC ile geliştirilmiş, MSSQL destekli kapsamlı dernek yönetim sistemi.",
                BadgeText = "Canlı Demo",
                TechStack = ".NET 10, C#, EF Core, MSSQL, ASP.NET MVC",
                IsActive = true,
                IsFeatured = true,
                DisplayOrder = 1,
                CreatedAt = DateTime.UtcNow
            });

            await context.SaveChangesAsync();
            logger.LogInformation("[DbSeeder] Örnek proje kaydı eklendi.");
        }

        // ---- Faz 2: Dil Kartları (İngilizce & Fransızca) Seeding ----
        if (!await context.Languages.AnyAsync())
        {
            var en = new Language { Code = "en", Name = "İngilizce", FlagIcon = "🇬🇧", IsActive = true, CreatedAtUtc = DateTime.UtcNow };
            var fr = new Language { Code = "fr", Name = "Fransızca", FlagIcon = "🇫🇷", IsActive = true, CreatedAtUtc = DateTime.UtcNow };
            context.Languages.AddRange(en, fr);
            await context.SaveChangesAsync();

            context.Flashcards.AddRange(
                new Flashcard { LanguageId = en.Id, Category = "Günlük Konuşma", FrontWordOrPhrase = "Take it with a grain of salt", BackMeaning = "İhtiyatla yaklaşmak, tamamen doğru kabul etmemek", ExampleSentence = "Take online rumors with a grain of salt.", PronunciationHint = "teyk it vid e greyn of solt", DifficultyLevel = 3, IsPhrase = true },
                new Flashcard { LanguageId = en.Id, Category = "İş & Yazılım", FrontWordOrPhrase = "Under the hood", BackMeaning = "Arka planda, sistemin iç yapısında", ExampleSentence = "Let's inspect how EF Core compiles queries under the hood.", PronunciationHint = "andır dı hud", DifficultyLevel = 2, IsPhrase = true },
                new Flashcard { LanguageId = en.Id, Category = "Günlük Konuşma", FrontWordOrPhrase = "Make up your mind", BackMeaning = "Kararını vermek", ExampleSentence = "Take your time and make up your mind.", PronunciationHint = "meyk ap yor maynd", DifficultyLevel = 2, IsPhrase = true },
                new Flashcard { LanguageId = en.Id, Category = "Deyimler", FrontWordOrPhrase = "Better late than never", BackMeaning = "Geç olsun güç olmasın", ExampleSentence = "He finally finished the book — better late than never!", PronunciationHint = "betır leyt den nevır", DifficultyLevel = 2, IsPhrase = true },
                new Flashcard { LanguageId = fr.Id, Category = "Günlük Konuşma", FrontWordOrPhrase = "Petit à petit, l'oiseau fait son nid", BackMeaning = "Damlaya damlaya göl olur (Kuş yuvasını yavaş yavaş yapar)", ExampleSentence = "N'abandonne pas : petit à petit, l'oiseau fait son nid.", PronunciationHint = "pöti a pöti, luazo fe son ni", DifficultyLevel = 3, IsPhrase = true },
                new Flashcard { LanguageId = fr.Id, Category = "Günlük Konuşma", FrontWordOrPhrase = "C'est-à-dire", BackMeaning = "Yani, diğer bir deyişle", ExampleSentence = "Nous partons demain, c'est-à-dire mardi matin.", PronunciationHint = "set-a-dir", DifficultyLevel = 2, IsPhrase = true },
                new Flashcard { LanguageId = fr.Id, Category = "Nezaket", FrontWordOrPhrase = "Je vous en prie", BackMeaning = "Rica ederim / Buyurun", ExampleSentence = "Merci beaucoup ! — Je vous en prie.", PronunciationHint = "jö vuz an pri", DifficultyLevel = 2, IsPhrase = true },
                new Flashcard { LanguageId = fr.Id, Category = "Günlük Konuşma", FrontWordOrPhrase = "À vrai dire", BackMeaning = "Doğrusunu söylemek gerekirse", ExampleSentence = "À vrai dire, je préfère le café turc.", PronunciationHint = "a vre dir", DifficultyLevel = 3, IsPhrase = true }
            );
            await context.SaveChangesAsync();
            logger.LogInformation("[DbSeeder] Başlangıç dil kartları eklendi.");
        }

        // ---- Faz 2: Notlar & Yazılar (Okuma Köşesi) Seeding ----
        if (!await context.ArticleNotes.AnyAsync())
        {
            context.ArticleNotes.AddRange(
                new ArticleNote
                {
                    Title = "Sabır ve İstikamet Üzerine Kısa Notlar",
                    Slug = "sabir-ve-istikamet-uzerine",
                    Category = "Hikmet & Ahlak",
                    Tags = "sabir,istikamet,tefekkur",
                    Summary = "Gündelik telaş içinde kalbi dingin tutmak, az ama devamlı olan hayra sarılmak üzerine kısa bir derleme.",
                    ContentMarkdown = "### Az Ama Devamlı Olan İş\n\nİnsanı olgunlaştıran şey bir gecede yapılan büyük hamleler değil, her gün istikrarla sürdürülen küçük iyiliklerdir.\n\n> \"Amellerin en makbulü, az da olsa devamlı olanıdır.\"\n\n### Günün Muhasebesi\n- Niyetini tazele.\n- Sözünü tartarak söyle.\n- Vaktini faydalı ilim ve güzel ahlakla bereketlendir.",
                    SourceAuthorOrReference = "Aile Defterinden Notlar",
                    IsPublished = true,
                    CreatedAtUtc = DateTime.UtcNow.AddDays(-2)
                },
                new ArticleNote
                {
                    Title = "İlim, Edep ve Tevazu Hakkında",
                    Slug = "ilim-edep-ve-tevazu-hakkinda",
                    Category = "Dini & Hikmetli Yazılar",
                    Tags = "ilim,edep,tevazu",
                    Summary = "Bilginin gerçek değerini edeple bulması ve insanın bildikçe tevazusunun artması üzerine düşünceler.",
                    ContentMarkdown = "### Edep İlmin Tacıdır\n\nBüyüklerimiz daima *\"Edep, ilimden önce gelir\"* buyurmuşlardır. İnsan ne kadar çok bilirse bilsin, kalbinde nezaket ve merhamet yoksa o bilgi yalnızca yük olur.\n\n### Tevazu\nBaşak doldukça boynunu eğer; gerçek hikmet sahibi de bildikçe mütevazılaşır.",
                    SourceAuthorOrReference = "Büyüklerden Hatıra Notlar",
                    IsPublished = true,
                    CreatedAtUtc = DateTime.UtcNow.AddDays(-1)
                },
                new ArticleNote
                {
                    Title = "Zamanın Bereketi ve Şükür",
                    Slug = "zamanin-bereketi-ve-sukur",
                    Category = "Tefekkür",
                    Tags = "zaman,bereket,sukur",
                    Summary = "Sabahın erken saatlerinin bereketi ve eldeki nimetlerin kıymetini bilmek üzerine kısa bir not.",
                    ContentMarkdown = "### Sabah Bereketi\n\nGüne erken ve şükürle başlamak, günün geri kalanına bambaşka bir huzur katar. Zihnin en berrak olduğu anlarda okunan iki sayfa, akşam yorgunluğunda okunan yirmi sayfadan daha kalıcıdır.",
                    SourceAuthorOrReference = "Okuma Köşesi",
                    IsPublished = true,
                    CreatedAtUtc = DateTime.UtcNow
                }
            );
            await context.SaveChangesAsync();
            logger.LogInformation("[DbSeeder] Başlangıç okuma köşesi yazıları eklendi.");
        }

        // ---- Faz 2: Mübareze Günlük Bulmaca Seeding ----
        if (!await context.DailyPuzzles.AnyAsync())
        {
            context.DailyPuzzles.AddRange(
                new DailyPuzzle
                {
                    Title = "Plevne Tabyası: Tek Turda Mat",
                    Description = "Rakip 26 güçle öne geçti! Elindeki 3 kartı doğru sırada oynayarak 26 veya üzeri güce ulaş ve tabyayı kurtar.",
                    EnemyPower = 26,
                    CardsJson = "[{\"id\":1,\"name\":\"Yeniçeri Ortası\",\"img\":\"yeniceri-ortasi.webp\",\"power\":7,\"effect\":\"none\",\"description\":\"Güç: 7 (Standart Piyade)\"},{\"id\":2,\"name\":\"Mehter Takımı\",\"img\":\"mehter-takimi.webp\",\"power\":0,\"effect\":\"horn_double\",\"description\":\"Sonraki tüm kartların gücünü 2 katına çıkarır!\"},{\"id\":3,\"name\":\"Şahi Topu\",\"img\":\"sahi-topu.webp\",\"power\":10,\"effect\":\"none\",\"description\":\"Güç: 10 (Ağır Kuşatma)\"}]",
                    SolutionOrderCsv = "2,3,1",
                    Hint = "Mehter Takımı'nı en başta çalarsan ardından gelen tüm birliklerin gücü 2 katına çıkar!",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new DailyPuzzle
                {
                    Title = "Mohaç Kuşatması: Kritik Salvo",
                    Description = "Rakip ordusu 28 güçte! Kartlarını öyle bir sırayla oyna ki hem kritik bonus hem de Mehter takviyesi maksimum etkiyi versin.",
                    EnemyPower = 28,
                    CardsJson = "[{\"id\":1,\"name\":\"Delibaşı Süvarisi\",\"img\":\"delibasi-suvarisi.webp\",\"power\":8,\"effect\":\"crit_bonus\",\"description\":\"Güç: 8 + 4 Kritik Bonus = 12\"},{\"id\":2,\"name\":\"Mehter Takımı\",\"img\":\"mehter-takimi.webp\",\"power\":0,\"effect\":\"horn_double\",\"description\":\"Ardından oynanan kartları 2x yapar!\"},{\"id\":3,\"name\":\"Azap Neferi\",\"img\":\"azap-neferi.webp\",\"power\":4,\"effect\":\"none\",\"description\":\"Güç: 4\"}]",
                    SolutionOrderCsv = "2,1,3",
                    Hint = "Önce Mehter'i açıp sonra Delibaşı Süvarisi ile kritik darbeyi indirirsen 32 güce ulaşırsın.",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                },
                new DailyPuzzle
                {
                    Title = "Akıncı Baskını: Gizli İstihbarat",
                    Description = "Rakip 24 güçle bekliyor. Casus desteğini ve Mehter borusunu doğru sırayla kullanarak zaferi kopar!",
                    EnemyPower = 24,
                    CardsJson = "[{\"id\":1,\"name\":\"Akıncı Beyi\",\"img\":\"akinci-beyi.webp\",\"power\":4,\"effect\":\"spy_boost\",\"description\":\"Güç: 4 + 6 İstihbarat Takviyesi = 10\"},{\"id\":2,\"name\":\"Mehter Takımı\",\"img\":\"mehter-takimi.webp\",\"power\":0,\"effect\":\"horn_double\",\"description\":\"Sonraki kartların gücünü 2x yapar!\"},{\"id\":3,\"name\":\"Yaya Kemankeş\",\"img\":\"yaya-kemankes.webp\",\"power\":4,\"effect\":\"none\",\"description\":\"Güç: 4\"}]",
                    SolutionOrderCsv = "2,1,3",
                    Hint = "Mehter borusunu ilk hamlede kullanmak her iki birliğin de gücünü ikiye katlar.",
                    IsActive = true,
                    CreatedAtUtc = DateTime.UtcNow
                }
            );
            await context.SaveChangesAsync();
            logger.LogInformation("[DbSeeder] Başlangıç günlük bulmacaları eklendi.");
        }

        // ---- Oyunhane Genişlemesi: 120 Türkçe Tabu Kartı Seeding ----
        if (!await context.TabooCards.AnyAsync())
        {
            context.TabooCards.AddRange(TabooSeedData.GetInitialCards());
            await context.SaveChangesAsync();
            logger.LogInformation("[DbSeeder] 120 adet Türkçe Tabu kartı veritabanına eklendi.");
        }
    }

    private static string GenerateCryptographicPassword(int length = 24)
    {
        const string upper = "ABCDEFGHJKLMNPQRSTUVWXYZ";
        const string lower = "abcdefghijkmnopqrstuvwxyz";
        const string digits = "23456789";
        const string symbols = "!@#$%*-_+=?";
        const string all = upper + lower + digits + symbols;

        var chars = new char[Math.Max(length, 24)];
        chars[0] = upper[RandomNumberGenerator.GetInt32(upper.Length)];
        chars[1] = lower[RandomNumberGenerator.GetInt32(lower.Length)];
        chars[2] = digits[RandomNumberGenerator.GetInt32(digits.Length)];
        chars[3] = symbols[RandomNumberGenerator.GetInt32(symbols.Length)];

        for (var i = 4; i < chars.Length; i++)
        {
            chars[i] = all[RandomNumberGenerator.GetInt32(all.Length)];
        }

        // Fisher-Yates kriptografik karıştırma
        for (var i = chars.Length - 1; i > 0; i--)
        {
            var j = RandomNumberGenerator.GetInt32(i + 1);
            (chars[i], chars[j]) = (chars[j], chars[i]);
        }

        return new string(chars);
    }
}
