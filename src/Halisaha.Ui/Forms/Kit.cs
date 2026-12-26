using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Halisaha.Web.Api;

namespace Halisaha.Web.Forms;

/// <summary>
/// Tanıtım sayfasında seçilen forma ve mevki. Kayıt sayfasına adreste gider (<c>?color=White&amp;number=10&amp;position=Midfielder</c>):
/// saklanan bir şey yok. Adresi herkes yazabilir; tanınmayan değer yok sayılır, son sözü sunucu söyler.
/// </summary>
public sealed record Kit(Jersey Jersey, Position? Position)
{
    public string RegisterUrl => $"/register?{JerseyQuery}{(Position is { } p ? $"&position={p}" : "")}";

    /// <summary>Google'dan dönünce: "Formanı seç" bu formayla açılır (Google'a giderken sayfa kapanır, seçim yalnızca adreste kalır).</summary>
    public string ChooseUrl => $"/me/jersey?{JerseyQuery}";

    private string JerseyQuery => string.Create(CultureInfo.InvariantCulture, $"color={Jersey.Color}&number={Jersey.Number}");

    public static bool TryParse(string? color, string? number, string? position, [NotNullWhen(true)] out Kit? kit)
    {
        kit = Named<JerseyColor>(color) is { } c && int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 99
            ? new Kit(new Jersey(c, n), Named<Position>(position))
            : null;
        return kit is not null;
    }

    // Enum.TryParse "3"ü de kabul eder; yalnızca ad geçerli.
    private static T? Named<T>(string? text) where T : struct, Enum =>
        text is not null && Enum.IsDefined(typeof(T), text) ? Enum.Parse<T>(text) : null;
}
