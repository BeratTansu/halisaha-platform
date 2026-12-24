using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// After a match is completed: may the organizer still record attendance, may players still rate? One place for both windows:
/// the commands (<c>Match.IsAttendanceOpen</c>, <c>Match.IsRatingOpen</c>) and the match page's buttons (Dilim 14) read the
/// same rule, so a button is never offered after its command has stopped accepting. Dilim 22: <paramref name="MvpVotingOpen"/>,
/// the MVP vote's time window (it also closes once the result is announced: <c>Match.IsMvpVotingOpen</c>).
/// Dilim 30: goals and assists, written by the player and approved by the organizer (<see cref="StatsPolicy"/>).
/// </summary>
public readonly record struct PostMatchWindows(bool AttendanceOpen, bool RatingOpen, bool MvpVotingOpen = false,
    bool StatsDeclarationOpen = false, bool StatsApprovalOpen = false)
{
    public static PostMatchWindows Closed => default;

    public static PostMatchWindows Of(MatchStatus status, DateTimeOffset? completedAt, DateTimeOffset now)
    {
        if (status != MatchStatus.Completed || completedAt is not { } completed || now < completed)
        {
            return Closed;
        }

        return new PostMatchWindows(
            now <= completed + MatchRules.AttendanceWindow,
            now <= completed + MatchRules.RatingWindow,
            now <= completed + MatchRules.MvpVotingWindow,
            now <= completed + MatchRules.StatsDeclarationWindow,
            now <= completed + MatchRules.StatsApprovalWindow);
    }
}
