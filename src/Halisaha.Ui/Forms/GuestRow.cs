using System.Globalization;
using Halisaha.Web.Api;

namespace Halisaha.Web.Forms;

/// <summary>
/// Formda bir +1 (Dilim 17, karar 17-3 B): var olanın Id'si (yenide yok), yazılan ad ve pozisyon; ikisi de isteğe bağlı.
/// Adın kısa hâli (<see cref="Preview"/>) yalnızca göstermek için: sunucu aynı kuralla kısaltır ve tam soyadı saklamaz.
/// </summary>
public sealed class GuestRow
{
    public const int MinNameLength = 2;
    public const int MaxNameLength = 30;

    private static readonly CultureInfo Turkish = CultureInfo.GetCultureInfo("tr-TR");

    public Guid? Id { get; init; }

    public string Name { get; set; } = string.Empty;

    public Position? Position { get; set; }

    public static GuestRow From(RosterGuest guest)
    {
        ArgumentNullException.ThrowIfNull(guest);
        // Eski cevapta liste yoksa +1 Id'siz gelir (Guid.Empty): yeni +1 gibi gönderilir.
        return new GuestRow { Id = guest.Id == Guid.Empty ? null : guest.Id, Name = guest.DisplayName ?? string.Empty, Position = guest.Position };
    }

    /// <summary>Kadroda görünecek ad: "Eren Erkul" → "Eren E."; boşsa "+1". Sunucudaki kuralın kopyası.</summary>
    public string Preview
    {
        get
        {
            var words = Words;
            if (words.Length == 0 || NameError is not null)
            {
                return "+1";
            }

            return words.Length == 1
                ? words[0]
                : $"{string.Join(' ', words[..^1])} {char.ToUpper(words[^1].First(char.IsLetter), Turkish)}.";
        }
    }

    /// <summary>Ad kuralı (sunucudakinin kopyası, yalnızca kolaylık için). Boş ad geçerli: "+1" görünür.</summary>
    public string? NameError
    {
        get
        {
            var words = Words;
            if (words.Length == 0)
            {
                return null;
            }

            var joined = string.Join(' ', words);
            return joined.Length is < MinNameLength or > MaxNameLength
                || !joined.All(c => char.IsLetter(c) || c is ' ' or '-' or '\'' or '’' or '.')
                || !words.All(word => word.Any(char.IsLetter))
                ? $"Ad {MinNameLength}–{MaxNameLength} harf olmalı; rakam ve işaret olmaz."
                : null;
        }
    }

    public object ToRequest() => new
    {
        id = Id,
        name = Words.Length == 0 ? null : string.Join(' ', Words),
        position = Position,
    };

    private string[] Words => Name.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
}
