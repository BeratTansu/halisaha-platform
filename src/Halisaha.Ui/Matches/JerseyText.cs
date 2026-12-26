using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>Forma renklerinin sırası ve Türkçe adları (Dilim 29). Renk değerleri CSS'te (<c>.jersey-red</c> …).</summary>
public static class JerseyText
{
    public static readonly IReadOnlyList<(JerseyColor Value, string Name)> Colors =
    [
        (JerseyColor.Red, "Kırmızı"),
        (JerseyColor.Orange, "Turuncu"),
        (JerseyColor.Yellow, "Sarı"),
        (JerseyColor.Green, "Yeşil"),
        (JerseyColor.Turquoise, "Turkuaz"),
        (JerseyColor.Blue, "Mavi"),
        (JerseyColor.Purple, "Mor"),
        (JerseyColor.Pink, "Pembe"),
        (JerseyColor.White, "Beyaz"),
        (JerseyColor.Black, "Siyah"),
    ];

    /// <summary>CSS sınıfı: <c>jersey-red</c>.</summary>
    public static string Css(JerseyColor color) => $"jersey-{color.ToString().ToLowerInvariant()}";
}
