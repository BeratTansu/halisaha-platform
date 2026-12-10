using System.Globalization;
using Halisaha.Web.Api;

namespace Halisaha.Web.Forms;

/// <summary>
/// İlandan doldurmanın ekrandaki izi (Dilim 19, 19-V A): hangi alan ilandan geldi ve kanıtı ne, hangisi organizatörün seçimine
/// kaldı. Formun değerleri <see cref="NewMatchForm"/>'da; bu yalnızca etiketleri taşır. Organizatör alanı değiştirse de etiket
/// kalır (kanıt "ilanda ne yazıyordu"yu gösterir); yeni çözüm etiketleri baştan kurar.
/// </summary>
public sealed class ListingFill
{
    public const string Venue = "venue";
    public const string Date = "date";
    public const string Time = "time";
    public const string Type = "type";
    public const string TeamSize = "teamSize";
    public const string Guests = "guests";

    private static readonly string[] Fields = [Venue, Date, Time, Type, TeamSize, Guests];

    private readonly Dictionary<string, string> evidence = [];

    /// <summary>İlanda yazan ama kayıtlı sahalarda bulunamayan saha adı ("Seç"in nedeni).</summary>
    public string? UnmatchedVenue { get; private set; }

    /// <summary>Bir ilan çözüldü mü: çözülmediyse hiçbir alana etiket konmaz.</summary>
    public bool Parsed { get; private set; }

    public int Filled => evidence.Count;

    public int Left => Fields.Length - evidence.Count;

    /// <summary>"«yarın»"; bulunmadıysa <c>null</c>.</summary>
    public string? EvidenceOf(string field) => evidence.GetValueOrDefault(field);

    /// <summary>Çözüldü ama bu alan bulunamadı: "SEÇ".</summary>
    public bool NeedsPick(string field) => Parsed && !evidence.ContainsKey(field);

    public string Summary => Left == 0
        ? $"{Filled} alanı doldurdum. Kontrol et, sonra aç."
        : Filled == 0
            ? "İlanda forma girecek bilgi bulamadım. Formu sen doldur."
            : $"{Filled} alanı doldurdum, {Left} alan sende. Kontrol et, sonra aç.";

    /// <summary>
    /// Öneriyi forma koyar (saha hariç: ilçesinin sahaları yüklenmeden seçilemez, onu sayfa yapar). Açıklama boşsa sunucunun
    /// önerdiği metin (ilan, telefon ve e-postası çıkarılmış) oraya kopyalanır: kaleci, ücret gibi formda yeri olmayan bilgiler
    /// kaybolmasın, numara herkese açık açıklamaya düşmesin. Kurallara uymayan değer zaten gelmez.
    /// </summary>
    public void Apply(ListingSuggestion suggestion, NewMatchForm form)
    {
        ArgumentNullException.ThrowIfNull(suggestion);
        ArgumentNullException.ThrowIfNull(form);
        evidence.Clear();
        Parsed = true;
        UnmatchedVenue = suggestion.UnmatchedVenue;

        if (suggestion.Type is { } type)
        {
            form.Type = type.Value;
            evidence[Type] = Quote(type.Evidence);
        }

        if (suggestion.TeamSize is { } size)
        {
            form.TeamSize = size.Value;
            evidence[TeamSize] = Quote(size.Evidence);
        }

        if (suggestion.Date is { } date && DateOnly.TryParseExact(date.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day))
        {
            form.Date = day;
            evidence[Date] = Quote(date.Evidence);
        }

        if (suggestion.Time is { } time && TimeOnly.TryParseExact(time.Value, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock))
        {
            form.Time = clock;
            evidence[Time] = Quote(time.Evidence);
        }

        if (suggestion.Guests is { } guests)
        {
            form.ExternalPlayerCount = guests.Count;
            evidence[Guests] = guests.Missing is null
                ? Quote(guests.Evidence)
                : $"{Quote(guests.Evidence)} → sen + {guests.Count}";
        }

        if (string.IsNullOrWhiteSpace(form.Description) && !string.IsNullOrWhiteSpace(suggestion.Description))
        {
            form.Description = suggestion.Description.Trim();
        }
    }

    /// <summary>Saha ilçesiyle birlikte seçilebildiyse sayfa bunu çağırır.</summary>
    public void VenueChosen(ListingVenue venue)
    {
        ArgumentNullException.ThrowIfNull(venue);
        evidence[Venue] = Quote(venue.Evidence);
    }

    private static string Quote(string text) => $"«{text}»";
}
