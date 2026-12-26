using System.Globalization;
using Halisaha.Web.Api;

namespace Halisaha.Web.Forms;

/// <summary>
/// Maç aç formu (Dilim 13, karar 4A: önce ilçe, sonra o ilçenin sahaları). Buradaki kurallar sunucunun KOPYASI ve
/// yalnızca kolaylık için (Dilim 12 kalıbı): son sözü sunucu söyler, onun reddi de aynı alanın altına düşer.
/// Sunucudaki karşılıkları: MatchRules (2'ye 2 – 11'e 11, 30 gün, 500 karakter, 5000 TL), MatchSizes (kaça kaç → kapasite),
/// Match.Create (dışarıdan gelen organizatörün yerini almaz).
/// </summary>
public sealed class NewMatchForm
{
    public const int MinTeamSize = 2;
    public const int MaxTeamSize = 11;
    public const int MaxDescriptionLength = 500;
    public const int MaxPricePerPlayer = 5000;
    public static readonly TimeSpan MaxScheduleAhead = TimeSpan.FromDays(30);

    /// <summary>Saat listesi: yarım saatlik adımlar (halısaha saatleri böyle kiralanır).</summary>
    public static IReadOnlyList<TimeOnly> Times { get; } =
        [.. Enumerable.Range(0, 48).Select(i => new TimeOnly(i / 2, i % 2 * 30))];

    public int? ProvinceId { get; set; }

    public int? DistrictId { get; set; }

    public int? VenueId { get; set; }

    public DateOnly? Date { get; set; }

    public TimeOnly? Time { get; set; }

    public MatchType Type { get; set; } = MatchType.Mixed;

    /// <summary>"Kaça kaç?" (Dilim 16): 7 = 7'ye 7. Kapasiteyi sunucu hesaplar; burada yalnızca dışarıdan gelen kontrolü için.</summary>
    public int TeamSize { get; set; } = 7;

    /// <summary>Platformdan dolacak yer: karmada iki takım, rakiplide yalnızca bizimki. Sunucudaki MatchSizes'ın kopyası.</summary>
    public int Capacity => Type == MatchType.Mixed ? TeamSize * 2 : TeamSize;

    /// <summary>
    /// "Senin dışında getirdiğin kişiler" (Dilim 17, 17-3 B): her biri bir satır; adı ve pozisyonu isteğe bağlı.
    /// </summary>
    public List<GuestRow> Guests { get; } = [];

    /// <summary>Getirdiğin kişi sayısı = satır sayısı. Ayarlamak sondan adsız satır ekler ya da çıkarır.</summary>
    public int ExternalPlayerCount
    {
        get => Guests.Count;
        set
        {
            while (Guests.Count > Math.Max(value, 0))
            {
                Guests.RemoveAt(Guests.Count - 1);
            }

            while (Guests.Count < value)
            {
                Guests.Add(new GuestRow());
            }

            negativeCount = value < 0;
        }
    }

    private bool negativeCount;

    /// <summary>En çok kaç kişi getirebilir: kapasite eksi sen.</summary>
    public int MaxGuests => Math.Max(Capacity - 1, 0);

    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Kişi başı ücret, yazıldığı gibi (Dilim 34); boşsa ücret yazılmaz. Metin tutulur: sayı olmayan bir giriş sessizce silinmesin,
    /// altına mesaj düşsün.
    /// </summary>
    public string Price { get; set; } = string.Empty;

    /// <summary>Yazılan ücret tam sayıysa TL; boş ya da geçersizse <c>null</c>.</summary>
    public int? PricePerPlayer =>
        int.TryParse(Price.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var lira) ? lira : null;

    /// <summary>"Her hafta tekrarla" (Dilim 35).</summary>
    public bool RepeatsWeekly { get; set; }

    /// <summary>Karar 42: maçın havası; boşsa yazılmaz.</summary>
    public Tempo? Tempo { get; set; }

    /// <summary>Takımın adına açılan maç; boşsa benim maçım.</summary>
    public Guid? SquadId { get; set; }

    /// <summary>Sahası hazır takım maçı "Rakip bul"a da çıksın (Karar 42, Paket 2).</summary>
    public bool SeekOpponent { get; set; }

    /// <summary>Yalnızca rakipli takım maçı rakip arar.</summary>
    public bool SeeksOpponentAllowed => SquadId is not null && Type == MatchType.WithOpponent;

    /// <summary>Seçilen gün ve saat, kullanıcının saat diliminde; o günün saat farkıyla (20:00+03:00).</summary>
    public DateTimeOffset? StartsAt(TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (Date is not { } date || Time is not { } time)
        {
            return null;
        }

        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        return new DateTimeOffset(local, zone.GetUtcOffset(local));
    }

    /// <summary>Alan adı → Türkçe mesaj. Boşsa istek gönderilir.</summary>
    public Dictionary<string, string> Validate(TimeProvider clock)
    {
        ArgumentNullException.ThrowIfNull(clock);
        var errors = new Dictionary<string, string>();

        if (VenueId is null)
        {
            errors[nameof(VenueId)] = "Bir saha seç.";
        }

        if (Date is null)
        {
            errors[nameof(Date)] = "Gün seç.";
        }

        if (Time is null)
        {
            errors[nameof(Time)] = "Saat seç.";
        }
        else if (StartsAt(clock.LocalTimeZone) is { } startsAt)
        {
            var now = clock.GetUtcNow();
            if (startsAt <= now)
            {
                errors[nameof(Time)] = "Bu saat geçti. İleri bir saat seç.";
            }
            else if (startsAt > now + MaxScheduleAhead)
            {
                errors[nameof(Date)] = "En fazla 30 gün sonrası için maç açılabilir.";
            }
        }

        if (TeamSize is < MinTeamSize or > MaxTeamSize)
        {
            errors[nameof(TeamSize)] = SizeRange;
        }

        if (negativeCount)
        {
            errors[nameof(ExternalPlayerCount)] = "Sayı eksi olamaz.";
        }
        else if (ExternalPlayerCount > Capacity - 1)
        {
            // Organizatör de kadroda: getirdiği kişiler ona yer bırakmalı.
            errors[nameof(ExternalPlayerCount)] = "Seninle birlikte kişi sayısını aşıyor.";
        }

        if (Guests.Any(g => g.NameError is not null))
        {
            errors[nameof(Guests)] = "Getirdiğin kişilerden birinin adını kontrol et.";
        }

        if (!string.IsNullOrWhiteSpace(Price) && PricePerPlayer is not (>= 1 and <= MaxPricePerPlayer))
        {
            errors[nameof(Price)] = PriceRange;
        }

        if (Description.Trim().Length > MaxDescriptionLength)
        {
            errors[nameof(Description)] = $"Açıklama en fazla {MaxDescriptionLength} karakter olabilir.";
        }

        return errors;
    }

    /// <summary>
    /// Sunucunun reddini forma çevirir: koda göre alan ve Türkçe metin. Alanla eşleşmeyen red formun üstüne
    /// (<c>""</c> anahtarı) düşer.
    /// </summary>
    public static Dictionary<string, string> ErrorsFrom(ApiError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        var (field, text) = error.Code switch
        {
            "match.venue_not_found" or "match.venue_inactive" => (nameof(VenueId), "Bu saha artık maç açmaya kapalı. Başka saha seç."),
            "match.start_in_past" => (nameof(Time), "Bu saat geçti. İleri bir saat seç."),
            "match.start_too_far" => (nameof(Date), "En fazla 30 gün sonrası için maç açılabilir."),
            "match.invalid_team_size" or "match.invalid_capacity" or "match.mixed_capacity_odd" => (nameof(TeamSize), SizeRange),
            "match.invalid_external_count" or "match.capacity_exceeded" => (nameof(ExternalPlayerCount), "Seninle birlikte kişi sayısını aşıyor."),
            "guest.invalid_name" => (nameof(Guests), "Getirdiğin kişilerden birinin adını kontrol et."),
            "match.description_too_long" => (nameof(Description), $"Açıklama en fazla {MaxDescriptionLength} karakter olabilir."),
            "match.invalid_price" => (nameof(Price), PriceRange),
            "squad.match_too_close" => (nameof(Time), Matches.SquadText.Problem(error.Code)!),
            "squad.not_manager" or "squad.not_found" => ("", Matches.SquadText.Problem(error.Code)!),
            "match.player_profile_required" => ("", "Maç açmak için oyuncu profilin olmalı."),
            "validation.failed" => FirstFieldError(error),
            _ => ("", "Maç açılamadı. Tekrar dene."),
        };

        return new Dictionary<string, string> { [field] = text };
    }

    /// <summary>Gönderilecek gövde: CreateMatchRequest'in alanları. Organizatör gönderilmez, token'dan gelir.</summary>
    public object ToRequest(TimeZoneInfo zone) => new
    {
        venueId = VenueId,
        type = Type,
        startsAt = StartsAt(zone)?.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
        teamSize = TeamSize,
        externalPlayerCount = ExternalPlayerCount,
        guests = Guests.Select(g => g.ToRequest()).ToList(),
        description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        pricePerPlayer = PricePerPlayer,
        repeatsWeekly = RepeatsWeekly,
        tempo = Tempo,
        squadId = SquadId,
        seekOpponent = SeeksOpponentAllowed && SeekOpponent,
    };

    /// <summary>Düzenleme (Dilim 38): var olan maçın bilgileri, kullanıcının saat diliminde.</summary>
    public void Fill(MatchDetail match, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(match);
        var local = TimeZoneInfo.ConvertTime(match.StartsAt, zone).DateTime;
        (Date, Time) = (DateOnly.FromDateTime(local), TimeOnly.FromDateTime(local));
        (ProvinceId, DistrictId, VenueId) = (match.Venue.Province.Id, match.Venue.District.Id, match.Venue.Id);
        (Type, TeamSize) = (match.Type, match.TeamSize);
        Description = match.Description ?? "";
        Tempo = match.Tempo;
        Price = match.PricePerPlayer?.ToString(CultureInfo.InvariantCulture) ?? "";
    }

    /// <summary><c>PUT /api/matches/{id}</c> gövdesi: yalnızca düzenlenebilen alanlar.</summary>
    public object ToEditRequest(TimeZoneInfo zone) => new
    {
        venueId = VenueId,
        startsAt = StartsAt(zone)?.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture),
        description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
        pricePerPlayer = PricePerPlayer,
        tempo = Tempo,
    };

    private static string PriceRange => $"1 ile {MaxPricePerPlayer} arasında tam sayı yaz (TL) ya da boş bırak.";

    private static string SizeRange => $"Takım {MinTeamSize} ile {MaxTeamSize} kişi arasında olmalı.";

    private static (string Field, string Text) FirstFieldError(ApiError error)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["venueId"] = nameof(VenueId),
            ["startsAt"] = nameof(Time),
            ["type"] = nameof(Type),
            ["teamSize"] = nameof(TeamSize),
            ["externalPlayerCount"] = nameof(ExternalPlayerCount),
            ["description"] = nameof(Description),
            ["pricePerPlayer"] = nameof(Price),
        };

        foreach (var key in error.Errors.Keys)
        {
            if (map.TryGetValue(key, out var field))
            {
                return (field, "Bu alanı kontrol et.");
            }
        }

        return ("", "Maç açılamadı. Tekrar dene.");
    }
}
