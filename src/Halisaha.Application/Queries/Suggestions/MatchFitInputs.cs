using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Listings;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Suggestions;

/// <summary>
/// Ham satırları <see cref="MatchFit"/>'in girdilerine çevirir. İki yön (oyuncuya maç, organizatöre oyuncu) aynı çeviriden
/// geçer: puan iki tarafta da aynı tanımla hesaplanır (karar 20-1).
/// </summary>
internal static class MatchFitInputs
{
    /// <summary>Kaç geçmiş maçtan alışkanlık çıkarılır.</summary>
    public const int RecentMatches = 10;

    /// <summary>Günün dilimi Türkiye saatiyle (maçlar UTC saklanır).</summary>
    private static TimeZoneInfo Zone => ListingPipeline.Zone;

    public static DaySlot SlotOf(DateTimeOffset startsAt) => MatchFit.SlotOf(TimeZoneInfo.ConvertTime(startsAt, Zone));

    /// <summary>Profildeki seviye ve aldığı puanlar (Dilim 18'in gücü). Puan bilgisi okunamadıysa yalnızca seviye.</summary>
    public static double StrengthOf(SuggestionPlayerRow player, IReadOnlyDictionary<Guid, PlayerStatsSnapshot> stats) =>
        stats.TryGetValue(player.PlayerId, out var snapshot)
            ? PlayerStrength.Of(player.SkillLevel, snapshot.RatingAverage, snapshot.RatingCount)
            : player.SkillLevel;

    public static FitPlayer Player(SuggestionPlayerRow player, IReadOnlyDictionary<Guid, PlayerStatsSnapshot> stats) =>
        new(player.DistrictId, player.ProvinceId, player.Position, StrengthOf(player, stats), [.. player.RecentStarts.Select(SlotOf)]);

    /// <summary>
    /// Maçın tarafı. Kadronun ortalama gücü, seviyesi okunabilen üyelerden (silinmiş hesap sayılmaz); kimse yoksa bilinmiyor.
    /// </summary>
    public static FitMatch Match(SuggestionMatchRow match, IReadOnlyDictionary<Guid, PlayerStatsSnapshot> stats, int knownPlayers)
    {
        var strengths = match.RosterIds
            .Select(id => stats.TryGetValue(id, out var s) && s.SkillLevel is { } level
                ? PlayerStrength.Of(level, s.RatingAverage, s.RatingCount)
                : (double?)null)
            .OfType<double>()
            .ToList();

        return new FitMatch(
            match.DistrictId,
            match.ProvinceId,
            SlotOf(match.StartsAt),
            Domain.Entities.Match.CountMissing(match.Capacity, match.ExternalPlayerCount, match.RosterIds.Count),
            match.HasGoalkeeper,
            strengths.Count == 0 ? null : strengths.Average(),
            knownPlayers);
    }
}
