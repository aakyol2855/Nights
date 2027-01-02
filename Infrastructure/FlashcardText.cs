using static Nights.Infrastructure.Ui;

namespace Nights.Infrastructure;

/// <summary>Dil ve konu adlarının seçili dildeki karşılığı.</summary>
public static class FlashcardText
{
    public static string Language(string code, string fallback) => code.Trim().ToLowerInvariant() switch
    {
        "en" => T("İngilizce", "English"),
        "fr" => T("Fransızca", "French"),
        "de" => T("Almanca", "German"),
        "es" => T("İspanyolca", "Spanish"),
        "ar" => T("Arapça", "Arabic"),
        _ => fallback
    };

    public static string Category(string name) => name switch
    {
        "Günlük Konuşma" => T(name, "Daily Conversation"),
        "İş & Yazılım" => T(name, "Business & Software"),
        "Deyimler" => T(name, "Idioms"),
        "Nezaket" => T(name, "Politeness"),
        "Genel" => T(name, "General"),
        "Ev ve aile" => T(name, "Home and family"),
        "Yiyecek ve alışveriş" => T(name, "Food and shopping"),
        "Seyahat ve şehir" => T(name, "Travel and city"),
        "İş ve okul" => T(name, "Work and school"),
        "Sağlık ve beden" => T(name, "Health and body"),
        "Duygular ve kişilik" => T(name, "Feelings and personality"),
        "Zaman ve doğa" => T(name, "Time and nature"),
        "Toplum ve fikirler" => T(name, "Society and ideas"),
        "Teknoloji ve medya" => T(name, "Technology and media"),
        "Fiiller" => T(name, "Verbs"),
        "Sıfatlar ve zarflar" => T(name, "Adjectives and adverbs"),
        "Bağlaçlar" => T(name, "Linking words"),
        _ => name
    };
}
