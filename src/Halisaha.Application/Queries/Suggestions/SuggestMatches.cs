using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Queries.Players;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Suggestions;

public sealed record SuggestMatchesQuery(Guid ActorId);

/// <summary>Bir öneri: maç, arama satırıyla aynı biçimde, ve gösterilecek en fazla iki gerekçe.</summary>
public sealed record MatchSuggestionResult(MatchSummaryResult Match, IReadOnlyList<FitReason> Reasons);

/// <summary>
/// "Sana uygun maçlar" (Dilim 20, kararlar 20-1…20-5). HİÇBİR ŞEY YAZMAZ. Sıra: oyuncu kim (profil yoksa ya da silinmişse boş
/// liste) → aynı ildeki, hiçbir ilişkisi olmadığı katılınabilir maçlar → kadronun gücü ve tanıdıklar → <see cref="MatchFit"/>
/// → eşiğin üstündekiler, puanı büyükten; eşitlikte erken başlayan, sonra Id → en fazla beş. Kullanılan veri oyuncunun kendi
/// profili ve geçmişi; cevapta yalnızca herkese açık maç bilgisi ve gerekçe var (karar 20-6, KVKK notu).
/// </summary>
public sealed class SuggestMatchesHandler(
    ISuggestionQueries suggestions,
    IAvailabilityRepository availability,
    IPoolQueries pool,
    ITeammateQueries teammates,
    IFriendQueries friends,
    IPlayerStatsQueries stats,
    TimeProvider timeProvider)
{
    /// <summary>Puanlanacak aday üst sınırı: en erken bu kadar maç. Bir ilde bundan fazla açık maç demo ölçeğinde yok.</summary>
    public const int MaxCandidates = 100;

    public async Task<IReadOnlyList<MatchSuggestionResult>> HandleAsync(SuggestMatchesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        var players = await suggestions.GetPlayersAsync([query.ActorId], MatchFitInputs.RecentMatches, cancellationToken);
        if (players.Count == 0)
        {
            return [];
        }

        var me = players[0];
        var now = timeProvider.GetUtcNow();
        var candidates = await suggestions.ListCandidatesAsync(
            me.PlayerId, me.ProvinceId, now, MaxCandidates, cancellationToken);
        if (candidates.Count == 0)
        {
            return [];
        }

        var mates = (await teammates.ListAsync(me.PlayerId, ListTeammatesHandler.MaxTeammates, cancellationToken))
            .Select(t => t.PlayerId)
            .ToHashSet();
        var everyone = candidates.SelectMany(c => c.RosterIds).Append(me.PlayerId).ToHashSet();
        var snapshots = await stats.GetAsync(everyone, cancellationToken);

        var player = MatchFitInputs.Player(me, snapshots);

        // Dilim 27 (D9): müsaitlik filtre değil sinyal: günü ve dilimi kapsayan maç "Müsait olduğun saatte" alır.
        // D10: o gün o dilimde kadrosunda başka maç varsa o saatte müsait sayılmaz.
        var zone = Commands.Availability.AvailabilityClock.Zone;
        var mine = await availability.GetAsync(me.PlayerId, cancellationToken);
        HashSet<(DateOnly, Halisaha.Domain.Enums.AvailabilitySlots)> busy = mine is null
            ? []
            : (await pool.ListBusyAsync([me.PlayerId], now.AddDays(-1), cancellationToken)).GetValueOrDefault(me.PlayerId, [])
                .Select(start => AvailabilityWindow.WhenOf(TimeZoneInfo.ConvertTime(start, zone)))
                .ToHashSet();
        bool Available(SuggestionMatchRow match) =>
            mine is not null && mine.IsActive(now) && mine.Covers(match.StartsAt, zone)
            && !busy.Contains(AvailabilityWindow.WhenOf(TimeZoneInfo.ConvertTime(match.StartsAt, zone)));

        var suggested = candidates
            .Select(candidate => (
                Candidate: candidate,
                Fit: MatchFit.Score(
                    player, MatchFitInputs.Match(candidate, snapshots, candidate.RosterIds.Count(mates.Contains)), Available(candidate))))
            .Where(x => x.Fit.Points >= MatchFit.Threshold)
            .OrderByDescending(x => x.Fit.Points)
            .ThenBy(x => x.Candidate.StartsAt)
            .ThenBy(x => x.Candidate.Id)
            .Take(MatchFit.MaxSuggestions)
            .Select(x => new MatchSuggestionResult(Summary(x.Candidate), [.. x.Fit.Reasons.Take(MatchFit.ShownReasons)]))
            .ToList();

        // Dilim 26 (V5): "Mert bu maçta" şeritte de.
        if (suggested.Count == 0)
        {
            return suggested;
        }

        var inMatch = await friends.FriendsInMatchesAsync(query.ActorId, [.. suggested.Select(s => s.Match.Id)], cancellationToken);
        return [.. suggested.Select(s => s with { Match = s.Match with { Friends = inMatch.GetValueOrDefault(s.Match.Id) } })];
    }

    private static MatchSummaryResult Summary(SuggestionMatchRow match) => new(
        match.Id,
        match.Type,
        match.StartsAt,
        match.Capacity,
        Match.CountMissing(match.Capacity, match.ExternalPlayerCount, match.RosterIds.Count) - match.HeldSpots,
        match.VenueId,
        match.VenueName,
        match.DistrictName,
        DistanceKm: null,
        // Aday sorgusu ilişkisi olan maçı zaten almaz: rozet yok.
        MyStatus: null)
    {
        PricePerPlayer = match.PricePerPlayer,
        Tempo = match.Tempo,
        Squad = match.Squad,
    };
}
