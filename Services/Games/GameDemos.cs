using System.ComponentModel.DataAnnotations;
using Nights.Models.Entities;
using Nights.Services.Implementations;

namespace Nights.Services.Games;

/// <summary>
/// Oyunhane'deki oyunlar demo olarak da gösterilebilir. Container gerekmez: proje oyunun site içi adresini taşır,
/// /demo/{slug} adresi de doğrudan oyuna gider.
/// </summary>
public static class GameDemos
{
    private const string Prefix = "/oyunhane/";

    public static string PathOf(IGameModule game) => Prefix + game.Slug;

    public static string DemoSlug(Project project) =>
        DockerOrchestratorService.NormalizeSlug(string.IsNullOrWhiteSpace(project.Slug) ? project.Title : project.Slug, project.Id);

    /// <summary>
    /// Projenin demosu bir Oyunhane oyunuysa o oyun. Başka demosu olmayan projede aynı adlı oyun da sayılır.
    /// </summary>
    public static IGameModule? GameOf(this IGameRegistryService games, Project project)
    {
        if (project.IsDemoEnabled) return null;
        if (string.IsNullOrWhiteSpace(project.LiveDemoUrl)) return games.GetBySlug(DemoSlug(project));
        return IsGamePath(project.LiveDemoUrl) ? games.GetBySlug(project.LiveDemoUrl[Prefix.Length..]) : null;
    }

    public static bool IsGamePath(string? url) =>
        url != null && url.StartsWith(Prefix, StringComparison.Ordinal)
        && url.Length > Prefix.Length
        && url.AsSpan(Prefix.Length).IndexOfAnyExcept("abcdefghijklmnopqrstuvwxyz0123456789-") < 0;
}

/// <summary>Tam web adresi ya da bir Oyunhane oyununun site içi adresi.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class DemoAddressAttribute : ValidationAttribute
{
    public override bool IsValid(object? value) =>
        value is not string { Length: > 0 } text
        || GameDemos.IsGamePath(text.Trim())
        || (Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https");
}
