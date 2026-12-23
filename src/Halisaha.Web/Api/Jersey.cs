namespace Halisaha.Web.Api;

/// <summary>Forma rengi (Dilim 29). Sayılar sunucudakiyle aynı; Türkçe adı ve rengi <see cref="Matches.JerseyText"/>'te.</summary>
public enum JerseyColor
{
    Red = 1, Orange = 2, Yellow = 3, Green = 4, Turquoise = 5, Blue = 6, Purple = 7, Pink = 8, White = 9, Black = 10,
}

/// <summary>Hazır avatar: forma rengi ve numarası (1–99). Seçilmediyse cevapta <c>null</c>, baş harfler görünür.</summary>
public sealed record Jersey(JerseyColor Color, int Number);
