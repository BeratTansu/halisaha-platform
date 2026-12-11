using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Me;

/// <summary>
/// What is stored about a player's profile questions (Dilim 22): lines, the level on the profile, when the questions were
/// last answered and the raw answers. Everything else is computed by <see cref="AssessmentResult.From"/>.
/// </summary>
public sealed record AssessmentSnapshot(
    Position PreferredPosition,
    PlayingSide Side,
    Position? SecondaryPosition,
    int SkillLevel,
    DateTimeOffset? AssessedAt,
    IReadOnlyDictionary<AssessmentQuestion, int> Answers);

/// <summary>
/// <c>GET/PUT /api/me/assessment</c> (Dilim 22): the questions' current state and the calculation for the result screen.
/// <see cref="IsPending"/>: an answer needed for today's lines is missing ("Profilini tamamla"). Then <see cref="Attributes"/>
/// are provisional (every attribute = the level, N22-5) and <see cref="Calculation"/> is <c>null</c>. Only the person sees it.
/// </summary>
public sealed record AssessmentResult(
    Position PreferredPosition,
    PlayingSide Side,
    Position? SecondaryPosition,
    int SkillLevel,
    bool IsPending,
    DateTimeOffset? AssessedAt,
    IReadOnlyDictionary<AssessmentQuestion, int> Answers,
    IReadOnlyList<AttributeScore> Attributes,
    AssessmentOutcome? Calculation)
{
    public static AssessmentResult From(AssessmentSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var (isPending, attributes, calculation) = Evaluate(
            snapshot.Answers, snapshot.PreferredPosition, snapshot.SecondaryPosition, snapshot.SkillLevel);
        return new AssessmentResult(
            snapshot.PreferredPosition,
            snapshot.Side,
            snapshot.SecondaryPosition,
            snapshot.SkillLevel,
            isPending,
            snapshot.AssessedAt,
            snapshot.Answers,
            attributes,
            calculation);
    }

    /// <summary>
    /// The one place that turns raw answers into what a client shows; <c>GET /api/me</c> uses it too, so the profile page and
    /// the result screen cannot disagree.
    /// </summary>
    public static (bool IsPending, IReadOnlyList<AttributeScore> Attributes, AssessmentOutcome? Calculation) Evaluate(
        IReadOnlyDictionary<AssessmentQuestion, int> answers, Position primary, Position? secondary, int skillLevel)
    {
        ArgumentNullException.ThrowIfNull(answers);
        if (!PlayerAssessment.IsComplete(answers, primary, secondary))
        {
            return (true, PlayerAssessment.Provisional(skillLevel, primary, secondary), null);
        }

        var outcome = PlayerAssessment.Evaluate(answers, primary, secondary);
        return (false, outcome.Attributes, outcome);
    }
}
