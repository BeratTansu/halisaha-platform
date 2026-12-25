using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>
/// "Rakip arıyoruz, sahamız yok" ilanı (Karar 42-4): gün ve günün parçası yeter, sahayı teklifi gönderen getirir. Sahası olan takım ilan
/// yazmaz, maçını açar ve onu aratır (<see cref="Match.SeeksOpponentSince"/>): aynı bilgi iki yerde durmasın.
/// </summary>
public class SquadAd
{
    public const int MaxOpenPerSquad = 3;

    /// <summary>Biten ilan bu kadar sonra silinir.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    public Guid Id { get; private set; }
    public Guid SquadId { get; private set; }

    /// <summary>İlanın ilçesi: takımın o günkü ilçesi. Takım sonradan taşınsa da ilan yerinde kalır.</summary>
    public int DistrictId { get; private set; }

    public DateOnly Day { get; private set; }

    /// <summary>Günün tek bir parçası ("perşembe akşam"); <see cref="AvailabilitySlots.Any"/> "saat fark etmez".</summary>
    public AvailabilitySlots Slot { get; private set; }

    public int TeamSize { get; private set; }
    public Tempo? Tempo { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>Günün o parçası bitince ilan da biter.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    /// <summary>Elle kapatıldı ya da rakip bulundu.</summary>
    public DateTimeOffset? ClosedAt { get; private set; }

    private SquadAd() { } // EF Core

    public bool IsOpenAt(DateTimeOffset now) => ClosedAt is null && now < ExpiresAt;

    /// <param name="open">Takımın bugün açık ilanları.</param>
    public static SquadAd Post(
        Squad squad, Guid actorId, DateOnly day, AvailabilitySlots slot, int teamSize, Tempo? tempo, IReadOnlyCollection<SquadAd> open,
        TimeZoneInfo zone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(squad);
        ArgumentNullException.ThrowIfNull(open);
        ArgumentNullException.ThrowIfNull(zone);
        if (slot is not (AvailabilitySlots.Day or AvailabilitySlots.Evening or AvailabilitySlots.Night or AvailabilitySlots.Any))
        {
            throw DomainException.Validation("squad_ad.invalid_slot", "Choose one part of the day, or any.");
        }

        if (teamSize is < MatchRules.MinTeamSize or > MatchRules.MaxTeamSize)
        {
            throw DomainException.Validation(
                "squad_ad.invalid_team_size", $"Team size must be between {MatchRules.MinTeamSize} and {MatchRules.MaxTeamSize}.");
        }

        if (tempo is { } given && !Enum.IsDefined(given))
        {
            throw DomainException.Validation("squad_ad.invalid_tempo", "Tempo must be one of the defined values.");
        }

        var expiresAt = EndOf(day, slot, zone);
        if (expiresAt <= now)
        {
            throw DomainException.Validation("squad_ad.day_in_past", "Choose a day that has not passed.");
        }

        if (day > DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now + MatchRules.MaxScheduleAhead, zone).DateTime))
        {
            throw DomainException.Validation("squad_ad.day_too_far", $"The day must be within {MatchRules.MaxScheduleAhead.TotalDays} days.");
        }

        squad.EnsureManager(actorId);
        if (open.Any(a => a.Day == day && a.Slot == slot))
        {
            throw OfferErrors.AdExists();
        }

        if (open.Count >= MaxOpenPerSquad)
        {
            throw OfferErrors.TooManyAds();
        }

        return new SquadAd
        {
            Id = Guid.NewGuid(), SquadId = squad.Id, DistrictId = squad.DistrictId, Day = day, Slot = slot, TeamSize = teamSize, Tempo = tempo,
            CreatedAt = now, ExpiresAt = expiresAt,
        };
    }

    public void Close(DateTimeOffset now) => ClosedAt ??= now;

    // Gece ertesi sabah 06.00'ya kadar (AvailabilityWindow'daki anlam); gündüz ve akşam bir sonraki parça başlayınca biter.
    private static DateTimeOffset EndOf(DateOnly day, AvailabilitySlots slot, TimeZoneInfo zone)
    {
        var end = slot switch
        {
            AvailabilitySlots.Day => day.ToDateTime(new TimeOnly(AvailabilityWindow.EveningStartsAt, 0)),
            AvailabilitySlots.Evening => day.ToDateTime(new TimeOnly(AvailabilityWindow.NightStartsAt, 0)),
            _ => day.AddDays(1).ToDateTime(new TimeOnly(AvailabilityWindow.DayStartsAt, 0)),
        };
        return new DateTimeOffset(end, zone.GetUtcOffset(end)).ToUniversalTime();
    }
}
