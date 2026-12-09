using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Organizatörün bir +1 için tahmin ettiği seviye (Dilim 18, karar 18-3). Yalnızca bu istekte kullanılır, hiçbir yere yazılmaz:
/// üye olmayan biri hakkında saklanan değerlendirme olmasın diye.
/// </summary>
public sealed record GuestLevelEntry(Guid GuestId, int? Level);

public sealed record PreviewTeamBalanceQuery(Guid ActorId, Guid MatchId, IReadOnlyList<GuestLevelEntry?>? GuestLevels = null);

/// <summary>
/// Dengeleme önerisi: kadro, önerilen sahasıyla (<see cref="MatchRosterResult.Lineup"/>; yerler bu kadronun sırasını taşır) ve
/// açıklama için takım düzeyindeki sayılar (karar 18-6: oyuncu başına güç yok).
/// </summary>
public sealed record TeamBalancePreview(MatchRosterResult Roster, int DifferencePercent, int GoalkeepersA, int GoalkeepersB, int Moved);

/// <summary>Şekil: liste yoksa boş; her satırda +1 ve 1–5 seviye; aynı +1 iki kez yok.</summary>
public sealed class PreviewTeamBalanceQueryValidator : AbstractValidator<PreviewTeamBalanceQuery>
{
    public PreviewTeamBalanceQueryValidator()
    {
        RuleFor(q => q.GuestLevels!)
            .Must(levels => levels.Count <= MatchRules.MaxCapacity)
            .WithMessage($"At most {MatchRules.MaxCapacity} guest levels.")
            .Must(levels => levels.Where(l => l is not null).Select(l => l!.GuestId).Distinct().Count() == levels.Count(l => l is not null))
            .WithMessage("A guest can have only one level.")
            .When(q => q.GuestLevels is not null);

        RuleForEach(q => q.GuestLevels)
            .Must(l => l is not null && l.GuestId != Guid.Empty)
            .WithMessage("Each guest level needs a guest.")
            .Must(l => l is null || l.Level is >= MatchRules.MinSkillLevel and <= MatchRules.MaxSkillLevel)
            .WithMessage($"Level must be between {MatchRules.MinSkillLevel} and {MatchRules.MaxSkillLevel}.");
    }
}

/// <summary>
/// "Takımları dengele" (Dilim 18, kararlar 18-1…18-9). HİÇBİR ŞEY YAZMAZ: öneriyi hesaplar, organizatör "Uygula" deyince
/// istemci onu mevcut <c>PUT …/lineup</c> ile kaydeder ("hesaplayan kapı yazmaz, yazan kapı tek olur"). Kadro arada değiştiyse
/// o kapı 409 <c>lineup.roster_changed</c> der.
/// <para>
/// Sıra: şekil (400) → maç yok (404) → kim (403) → ne zaman / ne (409: açık değil, başladı, rakipli, iki üyeden az, seviyesi
/// verilen +1 maçta yok). Üyenin gücü <see cref="PlayerStrength"/>; seviyesi verilmeyen +1 üyelerin ortalaması sayılır ve
/// organizatör yerleştirdiyse takımında kalır, yerleştirmediyse algoritma koyar. Seviyesi verilen +1'i algoritma yerleştirir.
/// </para>
/// </summary>
public sealed class PreviewTeamBalanceHandler(
    IValidator<PreviewTeamBalanceQuery> validator,
    IMatchRepository matches,
    IMatchQueries queries,
    IPlayerStatsQueries stats,
    TimeProvider timeProvider)
{
    /// <summary>Seviyesi bilinmeyen üye (profil okunamadıysa): ölçeğin ortası.</summary>
    private const int UnknownLevel = (MatchRules.MinSkillLevel + MatchRules.MaxSkillLevel) / 2;

    public async Task<TeamBalancePreview> HandleAsync(PreviewTeamBalanceQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        await validator.ValidateAndThrowAsync(query, cancellationToken);
        var now = timeProvider.GetUtcNow();

        // Kuralı maçın kendisi söyler; okuma kilitsiz, çünkü bir şey yazılmıyor.
        var match = await matches.GetWithRosterAsync(query.MatchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        match.EnsureCanBalance(query.ActorId, now);

        var levels = (query.GuestLevels ?? []).ToDictionary(l => l!.GuestId, l => l!.Level!.Value);
        if (levels.Keys.Any(id => match.Guests.All(g => g.Id != id)))
        {
            throw LineupErrors.RosterChanged();
        }

        var roster = await queries.GetRosterAsync(query.MatchId, query.ActorId, now, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        var guests = roster.GuestList;
        if (roster.Players.Any(p => p.PlayerId is null) || guests.Any(g => g.Id == Guid.Empty))
        {
            throw new InvalidOperationException("The organizer's roster carries every player and guest id.");
        }

        // Şu anki saha: kimin hangi takımda olduğu (az kişiyi oynatan bölünme ve "kaç kişi takım değiştiriyor").
        var current = Lineups.Arrange(roster.Type, roster.Capacity,
            [.. guests.Select((g, i) => new LineupGuest(i, g.Position, g.Team, g.Line, g.Order))],
            [.. roster.Players.Select((p, i) => new LineupPlayer(i, p.Position, p.Team, p.Line, p.Order))],
            roster.FormationA, roster.FormationB);
        var playerTeams = TeamsOf(current, slot => slot.PlayerIndex);
        var guestTeams = TeamsOf(current, slot => slot.GuestIndex);

        var snapshots = await stats.GetAsync([.. roster.Players.Select(p => p.PlayerId!.Value)], cancellationToken);
        var strengths = roster.Players.Select(p => snapshots.TryGetValue(p.PlayerId!.Value, out var s)
            ? PlayerStrength.Of(s.SkillLevel ?? UnknownLevel, s.RatingAverage, s.RatingCount)
            : UnknownLevel).ToList();
        var memberAverage = strengths.Average();

        var candidates = roster.Players
            .Select((p, i) => new BalanceCandidate(p.PlayerId!.Value, IsGuest: false, p.Position, strengths[i], playerTeams.GetValueOrDefault(i)))
            .Concat(guests.Select((g, i) => levels.TryGetValue(g.Id, out var level)
                ? new BalanceCandidate(g.Id, IsGuest: true, g.Position, level, guestTeams.GetValueOrDefault(i))
                : new BalanceCandidate(g.Id, IsGuest: true, g.Position, memberAverage, guestTeams.GetValueOrDefault(i), FixedTeam: g.Team)))
            .ToList();

        var balance = TeamBalancer.Balance(MatchSizes.TeamSizeOf(roster.Type, roster.Capacity), candidates);

        // Önerinin sahası: yalnızca takım verilir, hat ve sıra kuralın (karar 18-5); diziliş de kadroya göre yeniden seçilir.
        var proposed = Lineups.Arrange(roster.Type, roster.Capacity,
            [.. guests.Select((g, i) => new LineupGuest(i, g.Position, balance.Teams[g.Id]))],
            [.. roster.Players.Select((p, i) => new LineupPlayer(i, p.Position, balance.Teams[p.PlayerId!.Value]))]);

        return new TeamBalancePreview(
            roster with { Lineup = proposed }, balance.DifferencePercent, balance.GoalkeepersA, balance.GoalkeepersB, balance.Moved);
    }

    private static Dictionary<int, Team?> TeamsOf(Lineup lineup, Func<LineupSlot, int?> index) =>
        lineup.Teams
            .SelectMany(team => team.Slots.Select(slot => (Index: index(slot), team.Team)))
            .Where(x => x.Index is not null)
            .ToDictionary(x => x.Index!.Value, x => (Team?)x.Team);
}
