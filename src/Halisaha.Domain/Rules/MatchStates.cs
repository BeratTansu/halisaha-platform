using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// The one place that turns a match's stored facts into the state a user sees (Dilim 7). Takes plain values, not a
/// <c>Match</c>, so a read query can use it without loading the entity and its roster.
/// </summary>
public static class MatchStates
{
    /// <remarks>
    /// Order matters: a stored decision (cancelled, completed) beats the clock, and the clock beats the roster.
    /// A full match that has kicked off is "Started", not "Full": nobody can join either way, and "Started" tells more.
    /// </remarks>
    public static MatchState Of(MatchStatus status, DateTimeOffset startsAt, int missingPlayers, DateTimeOffset now) => status switch
    {
        MatchStatus.Cancelled => MatchState.Cancelled,
        MatchStatus.Completed => MatchState.Completed,
        MatchStatus.Open when now > startsAt + MatchRules.CompletionWindow => MatchState.WithoutResult,
        MatchStatus.Open when now >= startsAt => MatchState.Started,
        MatchStatus.Open when missingPlayers <= 0 => MatchState.Full,
        MatchStatus.Open => MatchState.Open,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown match status."),
    };
}
