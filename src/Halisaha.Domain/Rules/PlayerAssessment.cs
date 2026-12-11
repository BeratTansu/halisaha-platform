using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// The profile questions and the starting level (Dilim 22, N22-5 and N22-6). Nothing here is stored: the raw answers are,
/// and everything else (attributes, weighted average, level) is computed from them, so a change of weights later recomputes
/// every profile from the same raw data ("ham veriyi asla atma").
/// <list type="bullet">
/// <item>Attribute questions have four options, from "below average" to "among the best". Answer <c>n</c> is attribute
/// <c>n + 1</c> (2..5): the middle option ("ortalardayım") is 3, the scale's average. 1 is left to the ratings (Dilim 22,
/// part 2): a self-assessment does not place anyone at the very bottom.</item>
/// <item>The level is a weighted average of the attributes, weights by the first line (N22-6). Experience moves only the
/// level: less than once a month −0.25, twice a week or more +0.25, a school or licensed team +0.25. Clamped to 1–5,
/// then rounded half away from zero (3.5 → 4).</item>
/// </list>
/// The weights are an expert guess; Dilim 24 can learn them from ratings.
/// </summary>
public static class PlayerAssessment
{
    /// <summary>The five field attributes, in the order the questions are asked and shown.</summary>
    public static readonly IReadOnlyList<PlayerAttribute> FieldAttributes =
        [PlayerAttribute.Pace, PlayerAttribute.Shooting, PlayerAttribute.Passing, PlayerAttribute.Technique, PlayerAttribute.Defending];

    public const decimal LowFrequencyAdjustment = -0.25m;
    public const decimal HighFrequencyAdjustment = 0.25m;
    public const decimal TeamHistoryAdjustment = 0.25m;

    // Frequency: 1 less than once a month, 2 two or three times a month, 3 once a week, 4 twice a week or more.
    // TeamHistory: 1 no, 2 a school or university team, 3 a licensed team.
    private const int RarelyAnswer = 1;
    private const int OftenAnswer = 4;
    private const int NoTeamAnswer = 1;

    private static readonly IReadOnlyDictionary<Position, IReadOnlyDictionary<PlayerAttribute, decimal>> Weights =
        new Dictionary<Position, IReadOnlyDictionary<PlayerAttribute, decimal>>
        {
            [Position.Defender] = Field(pace: 0.25m, shooting: 0.05m, passing: 0.20m, technique: 0.10m, defending: 0.40m),
            [Position.Midfielder] = Field(pace: 0.15m, shooting: 0.15m, passing: 0.35m, technique: 0.25m, defending: 0.10m),
            [Position.Forward] = Field(pace: 0.25m, shooting: 0.40m, passing: 0.10m, technique: 0.20m, defending: 0.05m),
            [Position.Goalkeeper] = new Dictionary<PlayerAttribute, decimal>
            {
                [PlayerAttribute.Passing] = 0.20m,
                [PlayerAttribute.Goalkeeping] = 0.80m,
            },
        };

    /// <summary>How many options a question has. Answers are 1..this.</summary>
    public static int OptionCount(AssessmentQuestion question) => question switch
    {
        AssessmentQuestion.TeamHistory => 3,
        _ when Enum.IsDefined(question) => 4,
        _ => throw new ArgumentOutOfRangeException(nameof(question), question, "Unknown question."),
    };

    /// <summary>Whether the goalkeeping question is asked: the first or the second line is goal (N22-3).</summary>
    public static bool AsksGoalkeeping(Position primary, Position? secondary) =>
        primary == Position.Goalkeeper || secondary == Position.Goalkeeper;

    /// <summary>The questions this player must answer: five attributes, goalkeeping if a line is goal, two about experience.</summary>
    public static IReadOnlyList<AssessmentQuestion> RequiredQuestions(Position primary, Position? secondary)
    {
        var questions = FieldAttributes.Select(QuestionOf).ToList();
        if (AsksGoalkeeping(primary, secondary))
        {
            questions.Add(AssessmentQuestion.Goalkeeping);
        }

        questions.Add(AssessmentQuestion.Frequency);
        questions.Add(AssessmentQuestion.TeamHistory);
        return questions;
    }

    /// <summary>
    /// Every required question has an answer. Extra answers do not matter: a goalkeeping answer kept after someone stops
    /// playing in goal stays, and is used again if they go back.
    /// </summary>
    public static bool IsComplete(IReadOnlyDictionary<AssessmentQuestion, int> answers, Position primary, Position? secondary)
    {
        ArgumentNullException.ThrowIfNull(answers);
        return RequiredQuestions(primary, secondary).All(answers.ContainsKey);
    }

    /// <summary>
    /// A submitted set must be exactly the required questions, each answer within its options (400). Stricter than
    /// <see cref="IsComplete"/>: a goalkeeping answer from a field player is a client mistake, not something to keep.
    /// </summary>
    public static void EnsureValid(IReadOnlyDictionary<AssessmentQuestion, int> answers, Position primary, Position? secondary)
    {
        ArgumentNullException.ThrowIfNull(answers);
        var required = RequiredQuestions(primary, secondary);

        foreach (var (question, answer) in answers)
        {
            if (!required.Contains(question))
            {
                throw DomainException.Validation("assessment.unexpected_answer", $"Question '{question}' is not asked for these lines.");
            }

            if (answer < 1 || answer > OptionCount(question))
            {
                throw DomainException.Validation("assessment.invalid_answer", $"Answer to '{question}' must be between 1 and {OptionCount(question)}.");
            }
        }

        if (required.Where(q => !answers.ContainsKey(q)).Select(q => (AssessmentQuestion?)q).FirstOrDefault() is { } missing)
        {
            throw DomainException.Validation("assessment.missing_answer", $"Question '{missing}' has no answer.");
        }
    }

    /// <summary>The attribute an answer stands for: 1..4 → 2..5.</summary>
    public static int AttributeValue(int answer) => answer + 1;

    /// <summary>
    /// The full calculation for the result screen ("Nasıl hesaplandı"). Call only with a complete set
    /// (<see cref="IsComplete"/>).
    /// </summary>
    public static AssessmentOutcome Evaluate(IReadOnlyDictionary<AssessmentQuestion, int> answers, Position primary, Position? secondary)
    {
        if (!IsComplete(answers, primary, secondary))
        {
            throw new InvalidOperationException("The assessment is not complete for these lines.");
        }

        var weights = Weights[primary];
        var attributes = AttributesOf(primary, secondary)
            .Select(attribute => new AttributeScore(
                attribute, AttributeValue(answers[QuestionOf(attribute)]), weights.GetValueOrDefault(attribute)))
            .ToList();

        var average = attributes.Sum(a => a.Value * a.Weight);
        var frequency = answers[AssessmentQuestion.Frequency] switch
        {
            RarelyAnswer => LowFrequencyAdjustment,
            OftenAnswer => HighFrequencyAdjustment,
            _ => 0m,
        };
        var team = answers[AssessmentQuestion.TeamHistory] == NoTeamAnswer ? 0m : TeamHistoryAdjustment;

        var clamped = Math.Clamp(average + frequency + team, MatchRules.MinSkillLevel, MatchRules.MaxSkillLevel);
        var level = (int)Math.Round(clamped, MidpointRounding.AwayFromZero);
        return new AssessmentOutcome(attributes, average, frequency, team, level);
    }

    /// <summary>
    /// Attributes for someone who has not answered yet (existing profiles, N22-5): every attribute equals the level, so the
    /// rest of the system sees one consistent picture until the questions are answered.
    /// </summary>
    public static IReadOnlyList<AttributeScore> Provisional(int skillLevel, Position primary, Position? secondary)
    {
        var weights = Weights[primary];
        return AttributesOf(primary, secondary)
            .Select(attribute => new AttributeScore(attribute, skillLevel, weights.GetValueOrDefault(attribute)))
            .ToList();
    }

    public static AssessmentQuestion QuestionOf(PlayerAttribute attribute) =>
        Enum.IsDefined(attribute)
            ? (AssessmentQuestion)(int)attribute
            : throw new ArgumentOutOfRangeException(nameof(attribute), attribute, "Unknown attribute.");

    private static IEnumerable<PlayerAttribute> AttributesOf(Position primary, Position? secondary) =>
        AsksGoalkeeping(primary, secondary) ? [.. FieldAttributes, PlayerAttribute.Goalkeeping] : FieldAttributes;

    private static Dictionary<PlayerAttribute, decimal> Field(
        decimal pace, decimal shooting, decimal passing, decimal technique, decimal defending) => new()
        {
            [PlayerAttribute.Pace] = pace,
            [PlayerAttribute.Shooting] = shooting,
            [PlayerAttribute.Passing] = passing,
            [PlayerAttribute.Technique] = technique,
            [PlayerAttribute.Defending] = defending,
        };
}

/// <summary>One attribute on the result screen: its value (1–5) and how much it counts for this player's first line.</summary>
public sealed record AttributeScore(PlayerAttribute Attribute, int Value, decimal Weight);

/// <summary>
/// The calculation behind a level: attributes with weights, the weighted average, the two experience adjustments and the
/// result. Computed on every read; only <see cref="Level"/> is copied to the profile (it is read by search, suggestions and
/// balancing in SQL).
/// </summary>
public sealed record AssessmentOutcome(
    IReadOnlyList<AttributeScore> Attributes,
    decimal WeightedAverage,
    decimal FrequencyAdjustment,
    decimal TeamHistoryAdjustment,
    int Level);
