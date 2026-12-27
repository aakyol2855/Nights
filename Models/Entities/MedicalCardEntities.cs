namespace Nights.Models.Entities;

/// <summary>Yönetim panelinden tek dosya olarak yüklenen tıp kartı paketi.</summary>
public class MedicalCardPack
{
    public int Id { get; set; }

    /// <summary>Paketi hazırlayan aracın verdiği değişmez ad; aynı paket ikinci kez yüklenirse yenisi açılmaz.</summary>
    public string Key { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public bool IsActive { get; set; }

    /// <summary>İçerik değiştikçe artar; tarayıcılar paketi yalnızca bu sayı değişince yeniden indirir.</summary>
    public int Version { get; set; } = 1;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Boşsa yükleme yarıda kalmıştır; aynı dosya yeniden işlenince tamamlanır.</summary>
    public DateTime? CompletedAtUtc { get; set; }

    public ICollection<MedicalCard> Cards { get; set; } = new List<MedicalCard>();
}

public class MedicalCard
{
    public int Id { get; set; }
    public int PackId { get; set; }
    public MedicalCardPack? Pack { get; set; }

    /// <summary>Ders ve ön yüzden türetilen kimlik. İlerleme ve hata bildirimleri buna bağlıdır, paket silinse de kalır.</summary>
    public string Key { get; set; } = string.Empty;
    public string Subject { get; set; } = string.Empty;

    /// <summary>Dersin altındaki konu; eski paketlerde boştur.</summary>
    public string Topic { get; set; } = string.Empty;

    /// <summary>Konunun işlendiği sınıflar, küçükten büyüğe bitişik rakamlar ("46"). Boşsa sınıfı belirtilmemiştir.</summary>
    public string ClassYears { get; set; } = string.Empty;
    public string Front { get; set; } = string.Empty;

    /// <summary>Ön yüzün aksansız, küçük harfli hali; aynı kartın ikinci kez eklenmesini önler.</summary>
    public string FrontNormalized { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public string Info { get; set; } = string.Empty;
    public string Detail { get; set; } = string.Empty;

    /// <summary>[["ad","adres"], ...]</summary>
    public string SourcesJson { get; set; } = "[]";

    public string? ImageHash { get; set; }
    public string? ImageAuthor { get; set; }
    public string? ImageLicence { get; set; }
    public string? ImagePage { get; set; }
    public bool AsksImage { get; set; }

    public bool IsHidden { get; set; }
    public string ContentHash { get; set; } = string.Empty;
}

/// <summary>Bir üyenin bir karttaki tekrar durumu.</summary>
public class MedicalCardProgress
{
    public string UserId { get; set; } = string.Empty;
    public string CardKey { get; set; } = string.Empty;
    public double IntervalDays { get; set; }
    public DateTime DueAtUtc { get; set; }
    public int Reviews { get; set; }
    public int Lapses { get; set; }
    public DateTime FirstAtUtc { get; set; }

    /// <summary>Cevabın verildiği an; iki cihaz çakışırsa yenisi kalır.</summary>
    public DateTime UpdatedAtUtc { get; set; }
}

public class MedicalCardReport
{
    public int Id { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string CardKey { get; set; } = string.Empty;
    public string? Text { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? ResolvedAtUtc { get; set; }
}
