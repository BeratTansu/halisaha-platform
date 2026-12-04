using System.Globalization;
using Halisaha.Web.Api;

namespace Halisaha.Web.Forms;

/// <summary>
/// Maç aç formu (Dilim 13, karar 4A: önce ilçe, sonra o ilçenin sahaları). Buradaki kurallar sunucunun KOPYASI ve
/// yalnızca kolaylık için (Dilim 12 kalıbı): son sözü sunucu söyler, onun reddi de aynı alanın altına düşer.
/// Sunucudaki karşılıkları: MatchRules (2–30 kişi, 30 gün, 500 karakter), Match.Create (karma maçta çift sayı,
/// dışarıdan gelen organizatörün yerini almaz).
/// </summary>
public sealed class NewMatchForm
{
    public const int MinCapacity = 2;
    public const int MaxCapacity = 30;
    public const int MaxDescriptionLength = 500;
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

    public int Capacity { get; set; } = 14;

    /// <summary>"Senin dışında getirdiğin kişi": platformda olmayan arkadaşlar, yalnızca sayıları.</summary>
    public int ExternalPlayerCount { get; set; }

    public string Description { get; set; } = string.Empty;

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

        if (Capacity is < MinCapacity or > MaxCapacity)
        {
            errors[nameof(Capacity)] = $"Kişi sayısı {MinCapacity} ile {MaxCapacity} arasında olmalı.";
        }
        else if (Type == MatchType.Mixed && Capacity % 2 != 0)
        {
            errors[nameof(Capacity)] = "Karma maçta kişi sayısı çift olmalı (iki eşit takım).";
        }

        if (ExternalPlayerCount < 0)
        {
            errors[nameof(ExternalPlayerCount)] = "Sayı eksi olamaz.";
        }
        else if (ExternalPlayerCount > Capacity - 1)
        {
            // Organizatör de kadroda: getirdiği kişiler ona yer bırakmalı.
            errors[nameof(ExternalPlayerCount)] = "Seninle birlikte kişi sayısını aşıyor.";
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
            "match.invalid_capacity" => (nameof(Capacity), $"Kişi sayısı {MinCapacity} ile {MaxCapacity} arasında olmalı."),
            "match.mixed_capacity_odd" => (nameof(Capacity), "Karma maçta kişi sayısı çift olmalı (iki eşit takım)."),
            "match.invalid_external_count" or "match.capacity_exceeded" => (nameof(ExternalPlayerCount), "Seninle birlikte kişi sayısını aşıyor."),
            "match.description_too_long" => (nameof(Description), $"Açıklama en fazla {MaxDescriptionLength} karakter olabilir."),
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
        capacity = Capacity,
        externalPlayerCount = ExternalPlayerCount,
        description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
    };

    private static (string Field, string Text) FirstFieldError(ApiError error)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["venueId"] = nameof(VenueId),
            ["startsAt"] = nameof(Time),
            ["type"] = nameof(Type),
            ["capacity"] = nameof(Capacity),
            ["externalPlayerCount"] = nameof(ExternalPlayerCount),
            ["description"] = nameof(Description),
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
