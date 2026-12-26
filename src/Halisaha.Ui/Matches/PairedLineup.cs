using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>
/// İki takımın kadrosu tek sahada (Karar 42, Paket 2): biz altta, rakip üstte. Rakibin dizilişi kendi maçından gelir; yerler onun kadro
/// listesine bakar, bu yüzden sıra numaraları bizimkilerin ardına kaydırılır.
/// </summary>
public static class PairedLineup
{
    public static (Lineup Lineup, IReadOnlyList<RosterPlayer> Players, IReadOnlyList<RosterGuest> Guests)? Merge(MatchRoster ours, MatchRoster? theirs)
    {
        ArgumentNullException.ThrowIfNull(ours);
        if (ours.Lineup is not { } mine || theirs?.Lineup is not { } other
            || mine.Teams.FirstOrDefault(t => t.Team == Team.A) is not { } bottom || other.Teams.FirstOrDefault(t => t.Team == Team.A) is not { } top)
        {
            return null;
        }

        var (players, guests) = (ours.Players.Count, ours.GuestList.Count);
        return (
            new Lineup(false,
            [
                bottom,
                new TeamLineup(Team.B, top.Formation, [.. top.Slots.Select(s => s with { Player = s.Player + players, Guest = s.Guest + guests })]),
            ]),
            [.. ours.Players, .. theirs.Players], [.. ours.GuestList, .. theirs.GuestList]);
    }
}
