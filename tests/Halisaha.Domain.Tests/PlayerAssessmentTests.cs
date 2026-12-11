using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 22, N22-5 ve N22-6: profil soruları, özellikler ve başlangıç seviyesi.</summary>
public class PlayerAssessmentTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Cevaplar sırayla: hız, şut, pas, teknik, defans, sıklık, takım geçmişi (+ kalecilik). Varsayılan deneyim:
    /// haftada bir, takım yok → düzeltme yok.
    /// </summary>
    internal static Dictionary<AssessmentQuestion, int> Answers(
        int pace, int shooting, int passing, int technique, int defending, int frequency = 3, int team = 1, int? goalkeeping = null)
    {
        var answers = new Dictionary<AssessmentQuestion, int>
        {
            [AssessmentQuestion.Pace] = pace,
            [AssessmentQuestion.Shooting] = shooting,
            [AssessmentQuestion.Passing] = passing,
            [AssessmentQuestion.Technique] = technique,
            [AssessmentQuestion.Defending] = defending,
            [AssessmentQuestion.Frequency] = frequency,
            [AssessmentQuestion.TeamHistory] = team,
        };
        if (goalkeeping is { } gk)
        {
            answers[AssessmentQuestion.Goalkeeping] = gk;
        }

        return answers;
    }

    [Theory]
    [InlineData(Position.Defender)]
    [InlineData(Position.Midfielder)]
    [InlineData(Position.Forward)]
    [InlineData(Position.Goalkeeper)]
    public void Weights_SumToOne_ForEveryLine(Position line)
    {
        // Ağırlıklar toplamı 1 değilse herkes en üstü cevaplasa bile seviye 5 olmaz (ya da 5'i geçer, kırpılır).
        var outcome = PlayerAssessment.Evaluate(Answers(4, 4, 4, 4, 4, goalkeeping: 4), line, Position.Goalkeeper == line ? null : Position.Goalkeeper);

        Assert.Equal(1m, outcome.Attributes.Sum(a => a.Weight));
        Assert.Equal(5m, outcome.WeightedAverage);
    }

    [Fact]
    public void Forward_FromThePrototype_IsFour()
    {
        // Sonuç ekranındaki örnek: hız 4, şut 5, pas 3, teknik 4, defans 2 → 4·.25 + 5·.40 + 3·.10 + 4·.20 + 2·.05 = 4,2.
        var outcome = PlayerAssessment.Evaluate(Answers(3, 4, 2, 3, 1), Position.Forward, null);

        Assert.Equal([4, 5, 3, 4, 2], outcome.Attributes.Select(a => a.Value));
        Assert.Equal([0.25m, 0.40m, 0.10m, 0.20m, 0.05m], outcome.Attributes.Select(a => a.Weight));
        Assert.Equal(4.2m, outcome.WeightedAverage);
        Assert.Equal((0m, 0m, 4), (outcome.FrequencyAdjustment, outcome.TeamHistoryAdjustment, outcome.Level));
    }

    [Fact]
    public void SameAnswers_OnAnotherLine_GiveAnotherLevel()
    {
        // Mert hızlı ve şutör, defansı zayıf: forvette 4, defansta 3 (3,05 → 3). Ağırlık birinci hattan.
        var answers = Answers(3, 4, 2, 3, 1);

        Assert.Equal(4, PlayerAssessment.Evaluate(answers, Position.Forward, null).Level);
        Assert.Equal(3.05m, PlayerAssessment.Evaluate(answers, Position.Defender, null).WeightedAverage);
        Assert.Equal(3, PlayerAssessment.Evaluate(answers, Position.Defender, null).Level);
    }

    [Fact]
    public void HalfWayAverage_RoundsAwayFromZero_NotToEven()
    {
        // Defans: 2·.25 + 2·.05 + 2·.20 + 3·.10 + 3·.40 = 2,5 → 3. Math.Round'un varsayılanı (banker's) 2 verirdi.
        var outcome = PlayerAssessment.Evaluate(Answers(1, 1, 1, 2, 2), Position.Defender, null);

        Assert.Equal((2.5m, 3), (outcome.WeightedAverage, outcome.Level));
    }

    [Fact]
    public void HalfWay_AfterTheExperienceAdjustment_AlsoRoundsUp()
    {
        // Defans: 2·.25 + 3·.05 + 2·.20 + 4·.10 + 2·.40 = 2,25; okul takımı +0,25 → 2,5 → 3. Ondalıklar decimal: double'da
        // 2,25 + 0,25 = 2,4999… çıkıp 2'ye yuvarlanabilirdi.
        var outcome = PlayerAssessment.Evaluate(Answers(1, 2, 1, 3, 1, team: 2), Position.Defender, null);

        Assert.Equal((2.25m, 0.25m, 3), (outcome.WeightedAverage, outcome.TeamHistoryAdjustment, outcome.Level));
    }

    [Theory]
    [InlineData(1, 1, -0.25, 0, 3)]   // ayda 1'den az: 3,10 → 3
    [InlineData(2, 1, 0, 0, 3)]       // ayda 2–3: 3,35 → 3
    [InlineData(4, 1, 0.25, 0, 4)]    // haftada 2+: 3,60 → 4
    [InlineData(3, 2, 0, 0.25, 4)]    // okul takımı: 3,60 → 4
    [InlineData(3, 3, 0, 0.25, 4)]    // lisanslı: 3,60 → 4
    [InlineData(4, 3, 0.25, 0.25, 4)] // ikisi birden: 3,85 → 4
    public void Experience_MovesOnlyTheLevel(int frequency, int team, double frequencyAdjustment, double teamAdjustment, int level)
    {
        // Orta saha: 3·.15 + 3·.15 + 4·.35 + 3·.25 + 3·.10 = 3,35.
        var outcome = PlayerAssessment.Evaluate(Answers(2, 2, 3, 2, 2, frequency, team), Position.Midfielder, null);

        Assert.Equal(3.35m, outcome.WeightedAverage);
        Assert.Equal((decimal)frequencyAdjustment, outcome.FrequencyAdjustment);
        Assert.Equal((decimal)teamAdjustment, outcome.TeamHistoryAdjustment);
        Assert.Equal(level, outcome.Level);
        Assert.Equal([3, 3, 4, 3, 3], outcome.Attributes.Select(a => a.Value)); // özellikler deneyimden etkilenmez
    }

    [Fact]
    public void Level_IsClampedToTheScale()
    {
        var best = PlayerAssessment.Evaluate(Answers(4, 4, 4, 4, 4, frequency: 4, team: 3), Position.Forward, null);
        var worst = PlayerAssessment.Evaluate(Answers(1, 1, 1, 1, 1, frequency: 1), Position.Forward, null);

        Assert.Equal((5.5m, 5), (best.WeightedAverage + best.FrequencyAdjustment + best.TeamHistoryAdjustment, best.Level));
        Assert.Equal(2, worst.Level); // 2 − 0,25 = 1,75 → 2: kendi beyanıyla kimse en alta düşmez
    }

    [Fact]
    public void Goalkeeper_CountsPassingAndGoalkeepingOnly()
    {
        // Kaleci Emre: pas 3, kalecilik 5 → 0,6 + 4 = 4,6 → 5. Şutu ne olursa olsun.
        var outcome = PlayerAssessment.Evaluate(Answers(1, 4, 2, 1, 1, goalkeeping: 4), Position.Goalkeeper, null);

        Assert.Equal(4.6m, outcome.WeightedAverage);
        Assert.Equal(5, outcome.Level);
        Assert.Equal(6, outcome.Attributes.Count);
        Assert.Equal(0m, outcome.Attributes.Single(a => a.Attribute == PlayerAttribute.Shooting).Weight);
    }

    [Fact]
    public void SecondLineInGoal_AsksGoalkeeping_ButLevelComesFromTheFirstLine()
    {
        Assert.Contains(AssessmentQuestion.Goalkeeping, PlayerAssessment.RequiredQuestions(Position.Defender, Position.Goalkeeper));
        Assert.DoesNotContain(AssessmentQuestion.Goalkeeping, PlayerAssessment.RequiredQuestions(Position.Defender, Position.Forward));

        var outcome = PlayerAssessment.Evaluate(Answers(2, 2, 2, 2, 2, goalkeeping: 4), Position.Defender, Position.Goalkeeper);
        Assert.Equal((3m, 3), (outcome.WeightedAverage, outcome.Level));
        Assert.Equal(5, outcome.Attributes.Single(a => a.Attribute == PlayerAttribute.Goalkeeping).Value);
    }

    [Fact]
    public void FieldPlayer_SendingGoalkeeping_Is400()
    {
        var ex = Assert.Throws<DomainException>(() =>
            PlayerAssessment.EnsureValid(Answers(2, 2, 2, 2, 2, goalkeeping: 3), Position.Forward, null));

        Assert.Equal(("assessment.unexpected_answer", DomainErrorKind.Validation), (ex.Code, ex.Kind));
    }

    [Fact]
    public void Goalkeeper_WithoutGoalkeepingAnswer_Is400()
    {
        var ex = Assert.Throws<DomainException>(() => PlayerAssessment.EnsureValid(Answers(2, 2, 2, 2, 2), Position.Goalkeeper, null));

        Assert.Equal("assessment.missing_answer", ex.Code);
        Assert.Contains("Goalkeeping", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(AssessmentQuestion.Pace, 0)]
    [InlineData(AssessmentQuestion.Pace, 5)]
    [InlineData(AssessmentQuestion.TeamHistory, 4)] // üç seçenekli soru
    [InlineData(AssessmentQuestion.Frequency, -1)]
    public void AnswerOutsideTheOptions_Is400(AssessmentQuestion question, int answer)
    {
        var answers = Answers(2, 2, 2, 2, 2);
        answers[question] = answer;

        Assert.Equal("assessment.invalid_answer",
            Assert.Throws<DomainException>(() => PlayerAssessment.EnsureValid(answers, Position.Forward, null)).Code);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    public void AnswerAtTheEdges_IsAccepted(int answer)
    {
        PlayerAssessment.EnsureValid(Answers(answer, answer, answer, answer, answer, answer, team: answer == 4 ? 3 : 1), Position.Forward, null);
    }

    [Fact]
    public void Evaluate_WithAMissingAnswer_IsAProgrammingError()
    {
        Assert.Throws<InvalidOperationException>(() => PlayerAssessment.Evaluate(Answers(2, 2, 2, 2, 2), Position.Goalkeeper, null));
    }

    [Fact]
    public void Provisional_EveryAttributeIsTheLevel()
    {
        var provisional = PlayerAssessment.Provisional(4, Position.Defender, Position.Goalkeeper);

        Assert.Equal(6, provisional.Count);
        Assert.All(provisional, a => Assert.Equal(4, a.Value));
    }

    // --- PlayerProfile: tek kapı ---

    private static PlayerProfile Profile(Position position = Position.Forward) => new(Guid.NewGuid(), position, 34023);

    [Fact]
    public void NewProfile_IsPending_WithTheProvisionalLevel()
    {
        var profile = Profile();

        Assert.True(profile.IsAssessmentPending);
        Assert.Null(profile.Assessment);
        Assert.Null(profile.AssessedAt);
        Assert.Equal((MatchRules.ProvisionalSkillLevel, PlayingSide.Any, (Position?)null), (profile.SkillLevel, profile.Side, profile.SecondaryPosition));
    }

    [Fact]
    public void SubmitAssessment_WritesLinesAnswersAndTheComputedLevel()
    {
        var profile = Profile(Position.Defender);

        profile.SubmitAssessment(Position.Forward, PlayingSide.Right, Position.Midfielder, Answers(3, 4, 2, 3, 1), Now);

        Assert.False(profile.IsAssessmentPending);
        Assert.Equal((Position.Forward, PlayingSide.Right, (Position?)Position.Midfielder),
            (profile.PreferredPosition, profile.Side, profile.SecondaryPosition));
        Assert.Equal(4, profile.SkillLevel);
        Assert.Equal(Now, profile.AssessedAt);
        Assert.Equal(7, profile.AssessmentAnswers.Count);
        Assert.Equal(4.2m, profile.Assessment!.WeightedAverage);
    }

    [Fact]
    public void SubmitAgain_ChangesAnswersInPlace_AndDropsOnesNoLongerAsked()
    {
        var profile = Profile(Position.Goalkeeper);
        profile.SubmitAssessment(Position.Goalkeeper, PlayingSide.Any, null, Answers(2, 2, 2, 2, 2, goalkeeping: 4), Now);
        var pace = profile.AssessmentAnswers.Single(a => a.Question == AssessmentQuestion.Pace);

        profile.SubmitAssessment(Position.Forward, PlayingSide.Left, null, Answers(4, 2, 2, 2, 2), Now.AddDays(1));

        Assert.Same(pace, profile.AssessmentAnswers.Single(a => a.Question == AssessmentQuestion.Pace)); // aynı satır, yeni değer
        Assert.Equal(4, pace.Answer);
        Assert.DoesNotContain(profile.AssessmentAnswers, a => a.Question == AssessmentQuestion.Goalkeeping);
        Assert.Equal(Now.AddDays(1), profile.AssessedAt);
    }

    [Fact]
    public void InvalidSubmission_ChangesNothing()
    {
        // Önce doğrula, sonra değiştir: kaleci seçip kalecilik cevabı göndermeyen Ahmet'in hattı da değişmemeli.
        var profile = Profile(Position.Forward);

        Assert.Throws<DomainException>(() =>
            profile.SubmitAssessment(Position.Goalkeeper, PlayingSide.Any, null, Answers(4, 4, 4, 4, 4), Now));

        Assert.Equal((Position.Forward, 3, 0), (profile.PreferredPosition, profile.SkillLevel, profile.AssessmentAnswers.Count));
        Assert.Null(profile.AssessedAt);
    }

    [Fact]
    public void Goalkeeper_HasNoSide()
    {
        var profile = Profile();

        profile.SubmitAssessment(Position.Goalkeeper, PlayingSide.Left, null, Answers(2, 2, 2, 2, 2, goalkeeping: 2), Now);

        Assert.Equal(PlayingSide.Any, profile.Side);
    }

    [Theory]
    [InlineData(Position.Forward)]          // birinciyle aynı
    [InlineData((Position)9)]               // tanımsız
    public void InvalidSecondLine_Is400(Position secondary)
    {
        var ex = Assert.Throws<DomainException>(() =>
            Profile().SubmitAssessment(Position.Forward, PlayingSide.Center, secondary, Answers(2, 2, 2, 2, 2), Now));

        Assert.Equal("profile.invalid_secondary_position", ex.Code);
    }

    [Fact]
    public void UndefinedSide_Is400()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Profile().SubmitAssessment(Position.Forward, (PlayingSide)7, null, Answers(2, 2, 2, 2, 2), Now));

        Assert.Equal("profile.invalid_side", ex.Code);
    }

    [Fact]
    public void DeletedAccount_LosesItsAnswers_AndCannotSubmit()
    {
        var profile = Profile();
        profile.SubmitAssessment(Position.Forward, PlayingSide.Any, null, Answers(2, 2, 2, 2, 2), Now);

        profile.MarkDeleted(Now);

        Assert.Empty(profile.AssessmentAnswers);
        Assert.Null(profile.AssessedAt);
        Assert.Equal("profile.deleted", Assert.Throws<DomainException>(() =>
            profile.SubmitAssessment(Position.Forward, PlayingSide.Any, null, Answers(2, 2, 2, 2, 2), Now)).Code);
    }

    [Fact]
    public void ProfileEdit_ChangingTheFirstLine_RecomputesFromTheSameAnswers()
    {
        // Mert forvette 4 (4,2). Defansa geçer: aynı cevaplar defans ağırlıklarıyla 3,05 → 3. Seviyeyi yine tek kapı yazar.
        var profile = Profile();
        profile.SubmitAssessment(Position.Forward, PlayingSide.Right, null, Answers(3, 4, 2, 3, 1), Now);

        profile.Update(Position.Defender, PlayingSide.Left, null, 34023);

        Assert.Equal((3, false), (profile.SkillLevel, profile.IsAssessmentPending));
        Assert.Equal(Now, profile.AssessedAt); // cevaplar değişmedi
    }

    [Fact]
    public void ProfileEdit_IntoGoal_WithoutAGoalkeepingAnswer_IsPending_AndTheLevelStays()
    {
        // Ahmet kaleye geçer ama kalecilik sorusunu hiç cevaplamadı: hesaplanamaz, eski seviye kalır, "Profilini tamamla" döner.
        var profile = Profile();
        profile.SubmitAssessment(Position.Forward, PlayingSide.Right, null, Answers(3, 4, 2, 3, 1), Now);

        profile.Update(Position.Goalkeeper, PlayingSide.Right, null, 34023);

        Assert.Equal((4, true, PlayingSide.Any), (profile.SkillLevel, profile.IsAssessmentPending, profile.Side));
        Assert.Null(profile.Assessment);
    }
}
