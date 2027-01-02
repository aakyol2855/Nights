namespace Nights.Models.Entities;

/// <summary>Projenin ziyaretçiye gösterilen durumu. Değerler veritabanında sayı olarak durur, sırası değişmemeli.</summary>
public enum ProjectStatus : byte
{
    Live = 0,
    InProgress = 1,
    Planned = 2
}
