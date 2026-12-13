using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Matches;

/// <summary>
/// Dengelemenin hazırladığı girdi: kadro, şu anki saha, takım büyüklüğü ve herkesin dengeleme verisi. Problem dizilişlerle kurulur
/// (öneride organizatörün seçimi ya da serbest; elle düzenlenen taslağın puanında taslağın dizilişleri).
/// </summary>
internal sealed record BalanceSetup(
    Match Match,
    MatchRosterResult Roster, Lineup Current, int TeamSize, IReadOnlyList<BalancePlayer> Players, IReadOnlyList<RecentTeammates> Teammates)
{
    public BalanceProblem Problem(Formation? formationA, Formation? formationB) => new(TeamSize, Players, Teammates, formationA, formationB);

    /// <summary>Kadro listesindeki oyuncunun ya da +1'in kimliği; boş yer <c>null</c>.</summary>
    public Guid? IdOf(LineupSlot slot) =>
        slot.PlayerIndex is { } player ? Roster.Players[player].PlayerId
        : slot.GuestIndex is { } guest ? Roster.GuestList[guest].Id
        : null;
}

/// <summary>
/// Önizleme ve puan için aynı girdi (Dilim 25). Sıra Dilim 18'deki gibi: maç yok (404) → kim (403) → ne zaman / ne (409) →
/// seviyesi verilen +1 maçta yok (409 <c>lineup.roster_changed</c>). Okur, yazmaz.
/// <list type="bullet">
/// <item>Üye: güç <see cref="PlayerStrength"/>; özellikler profil soruları ile maçlarda alınan özellik puanlarının karışımı
/// (<see cref="BalanceAttributes.Blend"/>); pozisyonları ve tarafı profilden; son maçlarda oynadığı yerler ve takım arkadaşları
/// oynanan kadrolardan.</item>
/// <item>Seviyesi verilen +1: gücü ve her özelliği o seviye, yerini algoritma seçer.</item>
/// <item>Seviyesi verilmeyen +1: gücü ve özellikleri üyelerin ortalaması; organizatör yerleştirdiyse takımında kalır.</item>
/// </list>
/// </summary>
public sealed class TeamBalanceInputs(
    IMatchRepository matches,
    IMatchQueries queries,
    IPlayerStatsQueries stats,
    IBalanceProfileQueries profiles,
    TimeProvider timeProvider)
{
    /// <summary>Seviyesi bilinmeyen üye (profil okunamadıysa): ölçeğin ortası.</summary>
    private const int UnknownLevel = (MatchRules.MinSkillLevel + MatchRules.MaxSkillLevel) / 2;

    internal async Task<BalanceSetup> LoadAsync(
        Guid actorId, Guid matchId, IReadOnlyList<GuestLevelEntry?>? guestLevels, CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        // Kuralı maçın kendisi söyler; okuma kilitsiz, çünkü bir şey yazılmıyor.
        var match = await matches.GetWithRosterAsync(matchId, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        match.EnsureCanBalance(actorId, now);

        var levels = (guestLevels ?? []).ToDictionary(l => l!.GuestId, l => l!.Level!.Value);
        if (levels.Keys.Any(id => match.Guests.All(g => g.Id != id)))
        {
            throw Domain.Errors.LineupErrors.RosterChanged();
        }

        var roster = await queries.GetRosterAsync(matchId, actorId, now, cancellationToken) ?? throw MatchQueryErrors.NotFound();
        var guests = roster.GuestList;
        if (roster.Players.Any(p => p.PlayerId is null) || guests.Any(g => g.Id == Guid.Empty))
        {
            throw new InvalidOperationException("The organizer's roster carries every player and guest id.");
        }

        // Şu anki saha: kimin hangi takımda olduğu ("kaç kişi takım değiştiriyor").
        var current = Lineups.Arrange(roster.Type, roster.Capacity,
            [.. guests.Select((g, i) => new LineupGuest(i, g.Position, g.Team, g.Line, g.Order))],
            [.. roster.Players.Select((p, i) => new LineupPlayer(i, p.Position, p.Team, p.Line, p.Order))],
            roster.FormationA, roster.FormationB);
        var currentTeams = current.Teams
            .SelectMany(team => team.Slots.Select(slot => (Slot: slot, team.Team)))
            .Select(x => (Id: x.Slot.PlayerIndex is { } p ? roster.Players[p].PlayerId : x.Slot.GuestIndex is { } g ? guests[g].Id : null, x.Team))
            .Where(x => x.Id is not null)
            .ToDictionary(x => x.Id!.Value, x => x.Team);

        var memberIds = roster.Players.Select(p => p.PlayerId!.Value).ToList();
        var snapshots = await stats.GetAsync(memberIds, cancellationToken);
        var data = await profiles.GetAsync(memberIds, cancellationToken);

        var members = roster.Players.Select(p =>
        {
            var id = p.PlayerId!.Value;
            var level = snapshots.TryGetValue(id, out var s) ? s.SkillLevel ?? UnknownLevel : UnknownLevel;
            var strength = s is null ? UnknownLevel : PlayerStrength.Of(level, s.RatingAverage, s.RatingCount);
            if (!data.TryGetValue(id, out var profile))
            {
                return new BalancePlayer(id, IsGuest: false, p.Position, null, PlayingSide.Any, strength,
                    BalanceAttributes.Uniform(level), [], currentTeams.GetValueOrDefault(id));
            }

            var spots = profile.Recent
                .Select(r => new PlayedSpot(r.Line, r.Line == Position.Goalkeeper ? PlayingSide.Center : PlayedRoles.SideOf(r.Team, r.Formation, r.Line, r.Order)))
                .Distinct()
                .ToList();
            return new BalancePlayer(id, IsGuest: false, profile.Primary, profile.Secondary, profile.Side, strength,
                BalanceAttributes.Blend(profile.Assessed, profile.Ratings), spots, currentTeams.GetValueOrDefault(id));
        }).ToList();

        var memberAverage = members.Count == 0 ? UnknownLevel : members.Average(m => m.Strength);
        var guestPlayers = guests.Select(g => levels.TryGetValue(g.Id, out var level)
            ? new BalancePlayer(g.Id, IsGuest: true, g.Position, null, PlayingSide.Any, level, BalanceAttributes.Uniform(level), [],
                currentTeams.GetValueOrDefault(g.Id))
            : new BalancePlayer(g.Id, IsGuest: true, g.Position, null, PlayingSide.Any, memberAverage, BalanceAttributes.Uniform(memberAverage), [],
                currentTeams.GetValueOrDefault(g.Id), FixedTeam: g.Team));

        return new BalanceSetup(match, roster, current, MatchSizes.TeamSizeOf(roster.Type, roster.Capacity), [.. members, .. guestPlayers], TeammatesOf(data));
    }

    /// <summary>Aynı oynanmış maçta aynı takımdaki üye çiftleri, kaç kez (her iki oyuncunun da son maçlarından).</summary>
    private static List<RecentTeammates> TeammatesOf(IReadOnlyDictionary<Guid, BalanceProfileSnapshot> data)
    {
        var appearances = data
            .SelectMany(entry => entry.Value.Recent.Select(r => (Player: entry.Key, r.MatchId, r.Team)))
            .GroupBy(x => (x.MatchId, x.Team));

        var counts = new Dictionary<(Guid, Guid), int>();
        foreach (var group in appearances)
        {
            var players = group.Select(x => x.Player).Distinct().Order().ToList();
            for (var i = 0; i < players.Count; i++)
            {
                for (var j = i + 1; j < players.Count; j++)
                {
                    counts[(players[i], players[j])] = counts.GetValueOrDefault((players[i], players[j])) + 1;
                }
            }
        }

        return [.. counts.OrderBy(c => c.Key.Item1).ThenBy(c => c.Key.Item2).Select(c => new RecentTeammates(c.Key.Item1, c.Key.Item2, c.Value))];
    }
}
