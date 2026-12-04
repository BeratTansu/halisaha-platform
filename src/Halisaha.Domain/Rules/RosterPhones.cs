using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// G2 (Dilim 14): who sees a player's phone number on a match roster, and until when. A number is shown only when all three
/// hold: the viewer is on the roster (the organizer is on it too), the owner switched "show my phone on my rosters" on, and
/// the match is still open and less than <see cref="VisibleAfterStart"/> past its start. A cancelled, completed or
/// without-result match shows no numbers: the reason to call someone is the game itself.
/// The roster query repeats this rule in SQL (a C# method cannot run there); boundary tests bind the two.
/// </summary>
public static class RosterPhones
{
    /// <summary>Numbers stay visible this long after the start time ("where are you?" calls happen around kick-off).</summary>
    public static readonly TimeSpan VisibleAfterStart = TimeSpan.FromHours(3);

    /// <summary>Open and less than <see cref="VisibleAfterStart"/> past the start; exactly at the limit it is closed.</summary>
    public static bool IsWindowOpen(MatchStatus status, DateTimeOffset startsAt, DateTimeOffset now) =>
        status == MatchStatus.Open && now < startsAt + VisibleAfterStart;

    /// <summary>The number the viewer may see, or null. An owner who opted in but has no number shows nothing.</summary>
    public static string? Show(bool viewerOnRoster, bool windowOpen, bool ownerShows, string? phoneNumber) =>
        viewerOnRoster && windowOpen && ownerShows ? phoneNumber : null;
}
