namespace Nights.Models.Entities;

/// <summary>Bir yazıya verilen "Faydalı buldum" oyu. IP adresi tutulmaz.</summary>
public class ArticleHelpfulVote
{
    public int Id { get; set; }
    public int ArticleNoteId { get; set; }
    public ArticleNote? ArticleNote { get; set; }

    /// <summary>Üyenin kimliği; misafirde null.</summary>
    public string? UserId { get; set; }

    /// <summary>
    /// Aynı kişinin ikinci oyunu engeller. Misafirde tarayıcı çerezindeki rastgele sayının yazıya özel özetidir;
    /// farklı yazılardaki oylar birbirine bağlanamaz.
    /// </summary>
    public string VoterKey { get; set; } = string.Empty;
}
