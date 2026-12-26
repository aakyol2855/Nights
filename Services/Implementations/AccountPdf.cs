using System.Globalization;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Nights.Services.Implementations;

/// <summary>Üyenin "Verilerimi indir" belgesi: bölümler, satırlar ve hatıra fotoğrafları.</summary>
public sealed class AccountPdf(string owner, string email, bool english)
{
    public sealed record Entry(string Title, string? Meta = null, string? Body = null, string? ImagePath = null);

    private sealed record Section(string Title, List<Entry> Entries);

    private const string Ink = "#16202E";
    private const string Muted = "#5D6978";
    private const string Accent = "#8A6420";
    private const string Rule = "#D9D3C5";

    private readonly List<Section> _sections = [];
    private readonly CultureInfo _culture = CultureInfo.GetCultureInfo(english ? "en-US" : "tr-TR");

    private string T(string tr, string en) => english ? en : tr;

    public string Date(DateTime utc) => AuditLogService.ToTurkeyTime(utc).ToString("d MMMM yyyy, HH:mm", _culture);
    public string Day(DateTime date) => date.ToString("d MMMM yyyy", _culture);

    public void Add(string title, IEnumerable<Entry> entries)
    {
        var list = entries.ToList();
        if (list.Count > 0) _sections.Add(new Section(title, list));
    }

    public byte[] Render()
    {
        QuestPDF.Settings.License = LicenseType.Community;
        // Eksik bir harf (örn. nottaki emoji) belgeyi düşürmesin
        QuestPDF.Settings.CheckIfAllTextGlyphsAreAvailable = false;

        return Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(52);
            page.MarginVertical(46);
            page.DefaultTextStyle(t => t.FontSize(10.5f).FontColor(Ink).LineHeight(1.4f));

            page.Header().ShowOnce().PaddingBottom(22).Column(head =>
            {
                head.Item().Text("DİVAN").FontSize(12).Bold().FontColor(Accent);
                head.Item().PaddingTop(4).Text(T("Sitedeki kayıtların", "Your records on the site")).FontSize(25).Bold();
                head.Item().PaddingTop(4).Text($"{owner}, {email}").FontColor(Muted);
                head.Item().Text(T("Hazırlanma: ", "Prepared: ") + Date(DateTime.UtcNow)).FontColor(Muted);
            });

            page.Content().Column(col =>
            {
                if (_sections.Count == 0)
                    col.Item().Text(T("Henüz sana ait bir kayıt yok.", "There are no records of yours yet."));
                else
                    col.Item().PaddingBottom(8).Element(Summary);

                foreach (var section in _sections)
                {
                    col.Item().EnsureSpace(90).PaddingTop(20).PaddingBottom(6).BorderBottom(1.2f).BorderColor(Accent)
                        .PaddingBottom(4).Text(section.Title).FontSize(16).Bold();
                    foreach (var entry in section.Entries)
                        col.Item().BorderBottom(0.6f).BorderColor(Rule).PaddingVertical(7).Element(c => Row(c, entry));
                }
            });

            page.Footer().PaddingTop(14).Row(row =>
            {
                row.RelativeItem().Text(owner).FontSize(9).FontColor(Muted);
                row.AutoItem().Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(9).FontColor(Muted));
                    t.CurrentPageNumber();
                    t.Span(" / ");
                    t.TotalPages();
                });
            });
        })).GeneratePdf();
    }

    private void Summary(IContainer container) => container.Background("#F6F3EB").Padding(14).Column(col =>
    {
        foreach (var section in _sections)
            col.Item().Row(row =>
            {
                row.RelativeItem().Text(section.Title);
                row.AutoItem().Text(section.Entries.Count.ToString(_culture)).Bold();
            });
    });

    // Belgenin yazı tipinde emoji yok; yerine boş kutu çıkmasın
    private static string Clean(string text)
        => string.Concat(text.EnumerateRunes().Where(r => r.Value is < 0x2600 or (> 0x27BF and < 0xFE00)).Select(r => r.ToString())).Trim();

    private static void Row(IContainer container, Entry entry) => container.Row(row =>
    {
        row.Spacing(14);
        if (entry.ImagePath != null)
            row.ConstantItem(150).MaxHeight(150).Image(entry.ImagePath).FitArea();
        row.RelativeItem().Column(col =>
        {
            col.Item().Text(Clean(entry.Title)).Bold();
            if (!string.IsNullOrWhiteSpace(entry.Meta)) col.Item().Text(entry.Meta).FontSize(9.5f).FontColor(Muted);
            if (!string.IsNullOrWhiteSpace(entry.Body)) col.Item().PaddingTop(3).Text(Clean(entry.Body));
        });
    });
}
