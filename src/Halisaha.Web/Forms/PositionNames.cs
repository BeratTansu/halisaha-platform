namespace Halisaha.Web.Forms;

/// <summary>Pozisyonların Türkçe adları: kayıt formu ve profil aynı metni gösterir.</summary>
public static class PositionNames
{
    public static IReadOnlyList<(Position Value, string Name)> All { get; } =
    [
        (Position.Goalkeeper, "Kaleci"),
        (Position.Defender, "Defans"),
        (Position.Midfielder, "Orta saha"),
        (Position.Forward, "Forvet"),
    ];

    public static string Of(Position position) => All.First(p => p.Value == position).Name;
}
