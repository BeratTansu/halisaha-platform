using Halisaha.Domain.Common;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Errors;

/// <summary>Skor, gol ve asist hataları (Dilim 30).</summary>
public static class StatsErrors
{
    public const string ExceedsScoreCode = "stats.exceeds_score";

    internal static void EnsureInRange(int value)
    {
        if (value is < 0 or > MatchRules.MaxStat)
        {
            throw DomainException.Validation("stats.invalid_value", $"Goals, assists and scores must be between 0 and {MatchRules.MaxStat}.");
        }
    }

    public static DomainException NotParticipant() =>
        DomainException.Forbidden("stats.not_participant", "Only players of this match can write goals and assists in it.");

    public static DomainException NotCompleted() =>
        DomainException.Conflict("stats.match_not_completed", "Score, goals and assists open only after the match is completed.");

    public static DomainException WindowClosed() =>
        DomainException.Conflict("stats.window_closed", "The window for this match has closed.");

    /// <summary>Oynanan kadrosu olmayan eski maç: gol hangi takımın, belli değil.</summary>
    public static DomainException NoLineup() =>
        DomainException.Conflict("stats.no_lineup", "This match has no played lineup, so goals cannot be matched to a team.");

    public static DomainException NotPresent() =>
        DomainException.Conflict("stats.not_present", "Only players marked present have goals and assists.");

    public static DomainException AlreadyApproved() =>
        DomainException.Conflict("stats.already_approved", "The organizer has approved your goals and assists; they can no longer be changed.");

    public static DomainException ScoreRequired() =>
        DomainException.Conflict("stats.score_required", "Enter the score first.");

    public static DomainException NotDeclared() =>
        DomainException.Conflict("stats.not_declared", "This player has not written his goals and assists.");

    /// <summary>Organizatör ekrandaki değere bakarken oyuncu beyanını değiştirdi: görmediğini onaylamasın.</summary>
    public static DomainException DeclarationChanged() =>
        DomainException.Conflict("stats.declaration_changed", "A player changed his goals or assists meanwhile. Read the list again.");

    public static DomainException GuestNotFound() =>
        DomainException.Conflict("match.guest_not_found", "The guest is no longer in the match.");

    public static DomainException DuplicatePlayer() =>
        DomainException.Validation("stats.duplicate_player", "The same player appears twice.");

    /// <summary>Hangi takımda neyin kaç fazla olduğu hatanın verisinde: istemci cümleyi ondan kurar.</summary>
    public static DomainException ExceedsScore(IReadOnlyList<StatOverflow> overflows) =>
        new(DomainErrorKind.Conflict, ExceedsScoreCode, "A team has more goals or assists than its score.") { Data = { ["overflows"] = overflows } };
}
