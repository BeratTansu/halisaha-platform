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

    /// <summary>Oyuncu, oynadığı tek hatla (Dilim 27, D9: son oynadığı maçlardaki yerinden, yoksa profilinden).</summary>
    public static FitPlayer Player(SuggestionPlayerRow player, IReadOnlyDictionary<Guid, PlayerStatsSnapshot> stats) =>
        PlayerWithLines(player, stats, [MatchFit.LineOf(player.RecentLines, player.Position)]);

    /// <summary>Oyuncu, verilen hatlarla (havuzda: müsaitlikte seçtiği pozisyonlar).</summary>
    public static FitPlayer PlayerWithLines(SuggestionPlayerRow player, IReadOnlyDictionary<Guid, PlayerStatsSnapshot> stats, IReadOnlyList<Halisaha.Domain.Enums.Position> lines) =>
        new(player.DistrictId, player.ProvinceId, lines, StrengthOf(player, stats), [.. player.RecentStarts.Select(SlotOf)]);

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
            Domain.Entities.Match.CountMissing(match.Capacity, match.ExternalPlayerCount, match.RosterIds.Count) - match.HeldSpots,
            LineGaps.Of(match.Type, match.Capacity, match.FormationA, match.FormationB, match.RosterLines),
            strengths.Count == 0 ? null : strengths.Average(),
            knownPlayers);
    }
}
