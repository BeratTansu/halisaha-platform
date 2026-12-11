using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Entities;

/// <summary>
/// One raw answer to a profile question (Dilim 22, N22-5). Owned by <see cref="PlayerProfile"/>: it has no life of its own
/// and is changed only through <see cref="PlayerProfile.SubmitAssessment"/>. Attributes and the level are computed from these.
/// </summary>
public sealed class AssessmentAnswer
{
    public AssessmentQuestion Question { get; private set; }

    /// <summary>1..<c>PlayerAssessment.OptionCount(Question)</c>, the option chosen, from the top.</summary>
    public int Answer { get; private set; }

    private AssessmentAnswer() { } // EF Core

    internal AssessmentAnswer(AssessmentQuestion question, int answer) => (Question, Answer) = (question, answer);

    internal void Change(int answer) => Answer = answer;
}
