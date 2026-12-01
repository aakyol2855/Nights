using Nights.Models.Entities;

namespace Nights.Data;

/// <summary>
/// 120 adet özenle hazırlanmış Türkçe Tabu kartı havuzu (her biri 5 yasaklı kelime içerir).
/// </summary>
public static class TabooSeedData
{
    public static List<TabooCard> GetInitialCards()
    {
        var raw = new (string Word, string F1, string F2, string F3, string F4, string F5, string Cat)[]
        {
            // Günlük Hayat & Kültür (30)
            ("KAHVE", "Fincan", "Türk", "İçmek", "Fal", "Kafein", "Günlük"),
            ("ÇAY", "Bardak", "Demlik", "Rize", "Şeker", "Sıcak", "Günlük"),
            ("SİMİT", "Susam", "Fırın", "Kahvaltı", "Yuvarlak", "Ekmek", "Günlük"),
            ("BAKLAVA", "Tatlı", "Fıstık", "Şerbet", "Gaziantep", "Yufka", "Günlük"),
            ("HALI", "Dokuma", "Yer", "Kilim", "Desen", "Süpürge", "Günlük"),
            ("ŞEMSİYE", "Yağmur", "Islanmak", "Açmak", "Güneş", "Rüzgar", "Günlük"),
            ("ANAHTAR", "Kilit", "Kapı", "Açmak", "Metal", "Çilingir", "Günlük"),
            ("AYNA", "Bakmak", "Cam", "Yansıma", "Yüz", "Kırılmak", "Günlük"),
            ("SAAT", "Zaman", "Kol", "Dakika", "Saniye", "Duvar", "Günlük"),
            ("GÖZLÜK", "Görmek", "Cam", "Çerçeve", "Güneş", "Numara", "Günlük"),
            ("YASTIK", "Uyku", "Yatak", "Baş", "Kılıf", "Yumuşak", "Günlük"),
            ("MUM", "Ateş", "Karanlık", "Elektrik", "Doğum Günü", "Erime", "Günlük"),
            ("PUSULA", "Yön", "Kuzey", "Güney", "Harita", "İbre", "Günlük"),
            ("VALİZ", "Seyahat", "Tatil", "Kıyafet", "Havalimanı", "Tekerlek", "Günlük"),
            ("CÜZDAN", "Para", "Kart", "Deri", "Cep", "Kimlik", "Günlük"),
            ("TAKIM ELBİSE", "Ceket", "Kravat", "Düğün", "Pantolon", "Gömlek", "Günlük"),
            ("TERLİK", "Ayak", "Ev", "Plaj", "Giymek", "Anne", "Günlük"),
            ("PERDE", "Pencere", "Güneş", "Tül", "Kumaş", "Ev", "Günlük"),
            ("BALKON", "Ev", "Dışarı", "Manzara", "Çamaşır", "Kat", "Günlük"),
            ("ASANSÖR", "Kat", "Bina", "Yukarı", "Aşağı", "Düğme", "Günlük"),
            ("MERDİVEN", "Basamak", "Çıkmak", "İnmek", "Kat", "Tırmanmak", "Günlük"),
            ("POSTACI", "Mektup", "Zarf", "Kargo", "Kapı", "Adres", "Günlük"),
            ("BERBER", "Saç", "Sakal", "Makas", "Tıraş", "Kuaför", "Günlük"),
            ("ECZANE", "İlaç", "Reçete", "Hasta", "Doktor", "Nöbetçi", "Günlük"),
            ("MANAV", "Meyve", "Sebze", "Elma", "Domates", "Pazar", "Günlük"),
            ("FIRIN", "Ekmek", "Sıcak", "Pide", "Hamur", "Un", "Günlük"),
            ("KÜTÜPHANE", "Kitap", "Sessiz", "Okumak", "Raf", "Ödünç", "Günlük"),
            ("MÜZE", "Tarih", "Eser", "Gezmek", "Antik", "Bilet", "Günlük"),
            ("OTOBÜS", "Durak", "Şoför", "Yolcu", "Bilet", "Toplu Taşıma", "Günlük"),
            ("VAPUR", "Deniz", "Boğaz", "İskele", "Martı", "Gemi", "Günlük"),

            // Teknoloji & Yazılım (25)
            ("İNTERNET", "Web", "Bağlantı", "Wi-Fi", "Tarayıcı", "Site", "Teknoloji"),
            ("KLAVYE", "Tuş", "Yazmak", "Bilgisayar", "Fare", "Ekran", "Teknoloji"),
            ("YAPAY ZEKA", "Robot", "Algoritma", "Öğrenme", "Model", "Bilgisayar", "Teknoloji"),
            ("ŞİFRE", "Parola", "Giriş", "Gizli", "Hesap", "Güvenlik", "Teknoloji"),
            ("BULUT", "Depolama", "Sunucu", "İnternet", "Dosya", "Gökyüzü", "Teknoloji"),
            ("VİRÜS", "Bilgisayar", "Zararlı", "Antivirüs", "Bulaşmak", "Hastalık", "Teknoloji"),
            ("EKRAN", "Monitör", "Telefon", "Görüntü", "Piksel", "Dokunmatik", "Teknoloji"),
            ("BATARYA", "Pil", "Şarj", "Telefon", "Yüzde", "Bitmek", "Teknoloji"),
            ("KULAKLIK", "Müzik", "Ses", "Dinlemek", "Bluetooth", "Kablo", "Teknoloji"),
            ("DRONE", "Uçmak", "Kamera", "Kumanda", "Pervane", "Hava", "Teknoloji"),
            ("VERİTABANI", "Tablo", "SQL", "Kayıt", "Sorgu", "Sunucu", "Teknoloji"),
            ("ALGORİTMA", "Kod", "Adım", "Çözüm", "Programlama", "Mantık", "Teknoloji"),
            ("SUNUCU", "Server", "Hosting", "İnternet", "Veri", "Bilgisayar", "Teknoloji"),
            ("YAZICI", "Kağıt", "Mürekkep", "Çıktı", "Toner", "Fotokopi", "Teknoloji"),
            ("MİKROFON", "Ses", "Konuşmak", "Şarkı", "Kayıt", "Sahne", "Teknoloji"),
            ("KAMERA", "Fotoğraf", "Video", "Lens", "Çekmek", "Flaş", "Teknoloji"),
            ("NAVİGASYON", "Harita", "Yol", "GPS", "Tarif", "Araba", "Teknoloji"),
            ("QR KOD", "Kare", "Telefon", "Okutmak", "Menü", "Link", "Teknoloji"),
            ("PODCAST", "Ses", "Yayın", "Dinlemek", "Bölüm", "Radyo", "Teknoloji"),
            ("E-POSTA", "Mail", "Göndermek", "Gelen Kutusu", "Adres", "İnternet", "Teknoloji"),
            ("GÜNCELLEME", "Yeni", "Sürüm", "İndirmek", "Telefon", "Sistem", "Teknoloji"),
            ("YEDEKLEME", "Kopya", "Veri", "Kaybolmak", "Disk", "Kurtarmak", "Teknoloji"),
            ("KONTEYNER", "Docker", "Podman", "İzole", "Gemi", "Uygulama", "Teknoloji"),
            ("AÇIK KAYNAK", "GitHub", "Ücretsiz", "Kod", "Lisans", "Topluluk", "Teknoloji"),
            ("SİBER GÜVENLİK", "Hacker", "Saldırı", "Koruma", "Duvar", "Şifre", "Teknoloji"),

            // Tarih & Coğrafya (25)
            ("İSTANBUL", "Boğaz", "Köprü", "Ayasofya", "Marmara", "Fatih", "Coğrafya"),
            ("KAPADOKYA", "Balon", "Peri Bacası", "Nevşehir", "Turist", "Taş", "Coğrafya"),
            ("PAMUKKALE", "Denizli", "Beyaz", "Traverten", "Su", "Termal", "Coğrafya"),
            ("KARADENİZ", "Yağmur", "Yeşil", "Fındık", "Çay", "Hamsi", "Coğrafya"),
            ("OSMANLI", "Padişah", "İmparatorluk", "İstanbul", "Tarih", "Sultan", "Tarih"),
            ("YENİÇERİ", "Asker", "Osmanlı", "Ordu", "Kılıç", "Piyade", "Tarih"),
            ("MEHTER", "Müzik", "Davul", "Zurna", "Marş", "Osmanlı", "Tarih"),
            ("TUĞRA", "İmza", "Padişah", "Hat", "Ferman", "Osmanlı", "Tarih"),
            ("PİRAMİT", "Mısır", "Firavun", "Üçgen", "Çöl", "Mezar", "Tarih"),
            ("İPEK YOLU", "Ticaret", "Çin", "Kervan", "Avrupa", "Kumaş", "Tarih"),
            ("KERVANSARAY", "Yolcu", "Konaklama", "Ticaret", "Selçuklu", "Han", "Tarih"),
            ("ÇANAKKALE", "Savaş", "Boğaz", "Şehit", "1915", "Zafer", "Tarih"),
            ("ANKARA", "Başkent", "Anıtkabir", "Meclis", "Türkiye", "İç Anadolu", "Coğrafya"),
            ("AĞRI DAĞI", "Yüksek", "Zirve", "Kar", "Nuh", "Doğu", "Coğrafya"),
            ("VAN GÖLÜ", "Doğu", "Su", "Kedi", "Akdamar", "Büyük", "Coğrafya"),
            ("AKDENİZ", "Deniz", "Antalya", "Sıcak", "Tatil", "Güney", "Coğrafya"),
            ("SAHRA", "Çöl", "Kum", "Afrika", "Sıcak", "Deve", "Coğrafya"),
            ("AMAZON", "Orman", "Nehir", "Brezilya", "Yağmur", "Güney Amerika", "Coğrafya"),
            ("KUTUP", "Soğuk", "Buz", "Ayı", "Penguen", "Kuzey", "Coğrafya"),
            ("YANARDAĞ", "Lav", "Patlamak", "Ateş", "Dağ", "Duman", "Coğrafya"),
            ("DEPREM", "Sarsıntı", "Fay", "Yıkılmak", "Şiddet", "Bina", "Coğrafya"),
            ("ŞELALE", "Su", "Yüksek", "Dökülmek", "Nehir", "Doğa", "Coğrafya"),
            ("ADA", "Deniz", "Dört Taraf", "Su", "Kara", "Gemi", "Coğrafya"),
            ("OKYANUS", "Büyük", "Deniz", "Su", "Pasifik", "Atlas", "Coğrafya"),
            ("EFSANE", "Hikaye", "Eski", "Gerçek", "Masal", "Anlatmak", "Tarih"),

            // Bilim, Sanat & Spor (20)
            ("TELESKOP", "Yıldız", "Uzay", "Bakmak", "Gezegen", "Gözlem", "Bilim"),
            ("MİKROSKOP", "Küçük", "Hücre", "Laboratuvar", "Büyütmek", "Bakteri", "Bilim"),
            ("YERÇEKİMİ", "Newton", "Elma", "Düşmek", "Uzay", "Kuvvet", "Bilim"),
            ("ATOM", "Çekirdek", "Elektron", "Proton", "Madde", "Küçük", "Bilim"),
            ("OKSİJEN", "Nefes", "Hava", "Gaz", "Su", "Akciğer", "Bilim"),
            ("GÜNEŞ TUTULMASI", "Ay", "Karanlık", "Gökyüzü", "Gölge", "Gündüz", "Bilim"),
            ("PİYANO", "Tuş", "Siyah", "Beyaz", "Müzik", "Çalmak", "Sanat"),
            ("KEMAN", "Yay", "Tel", "Müzik", "Omuz", "Orkestra", "Sanat"),
            ("NEY", "Üflemek", "Kamış", "Tasavvuf", "Mevlana", "Müzik", "Sanat"),
            ("TİYATRO", "Sahne", "Oyuncu", "Perde", "Alkış", "İzleyici", "Sanat"),
            ("SİNEMA", "Film", "Perde", "Mısır", "Bilet", "Salon", "Sanat"),
            ("ROMAN", "Kitap", "Yazar", "Hikaye", "Sayfa", "Okumak", "Sanat"),
            ("ŞİİR", "Şair", "Kafiye", "Mısra", "Dize", "Duygu", "Sanat"),
            ("HEYKEL", "Taş", "Mermer", "Sanatçı", "Müze", "Yontmak", "Sanat"),
            ("FUTBOL", "Top", "Kale", "Gol", "Hakem", "Maç", "Spor"),
            ("BASKETBOL", "Pota", "Sayı", "Top", "Smaç", "Saha", "Spor"),
            ("SATRANÇ", "Şah", "Mat", "Vezir", "Tahta", "Hamle", "Spor"),
            ("OKÇULUK", "Yay", "Ok", "Hedef", "Atmak", "Kemankeş", "Spor"),
            ("YÜZME", "Havuz", "Deniz", "Su", "Kulaç", "Gözlük", "Spor"),
            ("MARATON", "Koşu", "Uzun", "Yarış", "Kilometre", "Bitiş", "Spor"),

            // Doğa, Hayvanlar & Kavramlar (20)
            ("KARTAL", "Kuş", "Uçmak", "Kanat", "Yüksek", "Pençe", "Doğa"),
            ("KAPLUMBAĞA", "Yavaş", "Kabuk", "Hayvan", "Yürümek", "Tavşan", "Doğa"),
            ("BUKALEMUN", "Renk", "Değiştirmek", "Kertenkele", "Gizlenmek", "Dil", "Doğa"),
            ("ARILIK", "Bal", "Kovan", "Arı", "Çiçek", "Sokmak", "Doğa"),
            ("KELEBEK", "Tırtıl", "Kanat", "Renkli", "Koza", "Uçmak", "Doğa"),
            ("YUNUS", "Deniz", "Balık", "Akıllı", "Zıplamak", "Yüzmek", "Doğa"),
            ("PENGUEN", "Kutup", "Kuş", "Uçamaz", "Buz", "Siyah Beyaz", "Doğa"),
            ("GÖKKUŞAĞI", "Yağmur", "Güneş", "Yedi", "Renk", "Gökyüzü", "Doğa"),
            ("KAR TANESİ", "Kış", "Beyaz", "Soğuk", "Yağmak", "Buz", "Doğa"),
            ("MEVSİM", "Yaz", "Kış", "İlkbahar", "Sonbahar", "Dört", "Doğa"),
            ("SABIR", "Beklemek", "Zor", "Sakin", "Dayanmak", "Öfke", "Kavram"),
            ("CESARET", "Korku", "Kahraman", "Yürek", "Atılmak", "Güçlü", "Kavram"),
            ("MERAK", "Sormak", "Bilmek", "Araştırmak", "İlgi", "Keşif", "Kavram"),
            ("ÖZLEM", "Hasret", "Uzak", "Sevmek", "Beklemek", "Kavuşmak", "Kavram"),
            ("TEVAZU", "Alçakgönüllü", "Kibir", "Mütevazı", "Edep", "Saygı", "Kavram"),
            ("STRATEJİ", "Plan", "Taktik", "Oyun", "Hamle", "Kazanmak", "Kavram"),
            ("NOSTALJİ", "Geçmiş", "Eski", "Hatıra", "Özlemek", "Çocukluk", "Kavram"),
            ("SÜRPRİZ", "Beklenmedik", "Hediye", "Şaşırmak", "Doğum Günü", "Gizli", "Kavram"),
            ("MİSAFİR", "Ev", "Gelmek", "Ağırlamak", "İkram", "Konuk", "Kavram"),
            ("YOLCULUK", "Gitmek", "Yol", "Araba", "Uçak", "Tatil", "Kavram")
        };

        return raw.Select(r => new TabooCard
        {
            Word = r.Word,
            Forbidden1 = r.F1,
            Forbidden2 = r.F2,
            Forbidden3 = r.F3,
            Forbidden4 = r.F4,
            Forbidden5 = r.F5,
            Category = r.Cat,
            IsActive = true,
            CreatedAtUtc = DateTime.UtcNow
        }).ToList();
    }
}
