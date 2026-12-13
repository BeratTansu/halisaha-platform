using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Experiments;

/// <summary>
/// D3'ün tabanı: Dilim 18'in yöntemi. Takımlar tam aramayla yalnızca güce (+ kaleci ve hat sayısı) göre bölünür
/// (<see cref="TeamBalancer"/>), sonra saha Dilim 15–16'nın yerleşim kuralıyla kurulur (<see cref="Lineups"/>: herkes kendi hattına,
/// diziliş kadronun pozisyonlarına en uyan katalog dizilişi). Sonuç beş ölçütle aynı fonksiyonla puanlanır.
/// </summary>
public static class CurrentMethod
{
    public static BalanceArrangement Arrange(BalanceProblem problem)
    {
        ArgumentNullException.ThrowIfNull(problem);
        var candidates = problem.Players
            .Select(p => new BalanceCandidate(p.Id, p.IsGuest, p.Primary, p.Strength, p.CurrentTeam, p.FixedTeam))
            .ToList();
        var teams = TeamBalancer.Balance(problem.TeamSize, candidates).Teams;

        var members = problem.Players.Where(p => !p.IsGuest).ToList();
        var guests = problem.Players.Where(p => p.IsGuest).ToList();
        var lineup = Lineups.Arrange(
            MatchType.Mixed,
            MatchSizes.CapacityOf(MatchType.Mixed, problem.TeamSize),
            [.. guests.Select((g, i) => new LineupGuest(i, g.Primary, teams[g.Id]))],
            [.. members.Select((m, i) => new LineupPlayer(i, m.Primary ?? throw new ArgumentException("Members have a position."), teams[m.Id]))],
            problem.FormationA,
            problem.FormationB);

        return BalanceArrangement.From(lineup, slot =>
            slot.PlayerIndex is { } player ? members[player].Id
            : slot.GuestIndex is { } guest ? guests[guest].Id
            : null);
    }
}
