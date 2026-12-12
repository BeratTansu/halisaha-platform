using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>A rater's value for one attribute (Dilim 22): 1–5, and whether he moved it from the general score.</summary>
public sealed record AttributeRatingInput(PlayerAttribute Attribute, int Value, bool Changed);

/// <summary>
/// Which attributes a rating holds (Dilim 22, N22-4). From the played lineup: whoever was in goal in this match is rated on
/// goalkeeping only, everyone else on the five field attributes. A match completed before Dilim 22 has no played lineup: its
/// ratings hold only the general score.
/// </summary>
public static class RatingAttributes
{
    public static IReadOnlyList<PlayerAttribute> Expected(Match match, Guid rateeId)
    {
        ArgumentNullException.ThrowIfNull(match);
        return For(match.HasPlayedLineup, match.ParticipationOf(rateeId)?.PlayedLine);
    }

    /// <summary>The same rule from read data (the rating sheet), so the sheet asks exactly what the command accepts.</summary>
    public static IReadOnlyList<PlayerAttribute> For(bool hasPlayedLineup, Position? playedLine) =>
        !hasPlayedLineup ? []
        : playedLine == Position.Goalkeeper ? [PlayerAttribute.Goalkeeping]
        : PlayerAssessment.FieldAttributes;
}

/// <summary>
/// The role a player had in a match, from the played lineup (Dilim 22, N22-1): his line and which side of it. Not stored:
/// computed from the line's order and how many places the formation gives that line. Left and right are the team's own:
/// team A plays up the screen and team B down it, so B's left is the screen's right.
/// </summary>
public static class PlayedRoles
{
    public static PlayingSide SideOf(Team team, Formation formation, Position line, int order)
    {
        ArgumentNullException.ThrowIfNull(formation);
        var slots = formation.SlotsFor(line);
        if (slots <= 1 || (slots % 2 == 1 && order == slots / 2))
        {
            return PlayingSide.Center;
        }

        var screenLeft = order < slots / 2.0;
        return screenLeft == (team == Team.A) ? PlayingSide.Left : PlayingSide.Right;
    }
}
