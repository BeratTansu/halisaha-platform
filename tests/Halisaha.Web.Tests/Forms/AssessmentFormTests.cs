using System.Text.Json;
using Halisaha.Web.Api;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Tests.Forms;

/// <summary>Dilim 22: adım adım profil sorularının istemci durumu ve sonuç cümleleri.</summary>
public class AssessmentFormTests
{
    private static Assessment Saved(Position position, Position? secondary, Dictionary<AssessmentQuestion, int> answers) =>
        new(position, PlayingSide.Left, secondary, 4, false, answers, [], null);

    [Fact]
    public void FieldPlayer_HasEightSteps_GoalkeeperNine()
    {
        var form = new AssessmentForm { Position = Position.Forward };
        Assert.Equal(8, form.StepCount);

        form.SecondaryPosition = Position.Goalkeeper;
        Assert.Equal(9, form.StepCount);
        Assert.Contains(AssessmentQuestion.Goalkeeping, form.Questions);
    }

    [Fact]
    public void ChoosingGoal_ClearsTheSide_AndASameSecondLine()
    {
        var form = new AssessmentForm { Position = Position.Forward, Side = PlayingSide.Right, SecondaryPosition = Position.Goalkeeper };

        form.ChoosePosition(Position.Goalkeeper);

        Assert.Equal((PlayingSide.Any, (Position?)null), (form.Side, form.SecondaryPosition));
    }

    [Fact]
    public void Next_WaitsForAnAnswer()
    {
        var form = new AssessmentForm();
        form.Next();
        Assert.Equal(0, form.Step); // mevki seçilmedi

        form.ChoosePosition(Position.Defender);
        form.Next();
        form.Next();
        Assert.Equal((1, AssessmentQuestion.Pace), (form.Step, form.CurrentQuestion)); // hız cevaplanmadı

        form.Choose(2);
        form.Next();
        Assert.Equal(AssessmentQuestion.Shooting, form.CurrentQuestion);
    }

    [Fact]
    public void Request_SendsOnlyTheQuestionsAskedForTodaysLines()
    {
        // Kaleden forvete geçen Emre'nin eski kalecilik cevabı gönderilmez: sunucu fazlasını 400'le reddederdi.
        var answers = new Dictionary<AssessmentQuestion, int>
        {
            [AssessmentQuestion.Pace] = 1, [AssessmentQuestion.Shooting] = 2, [AssessmentQuestion.Passing] = 3,
            [AssessmentQuestion.Technique] = 4, [AssessmentQuestion.Defending] = 1, [AssessmentQuestion.Goalkeeping] = 4,
            [AssessmentQuestion.Frequency] = 2, [AssessmentQuestion.TeamHistory] = 3,
        };
        var form = AssessmentForm.From(Saved(Position.Goalkeeper, null, answers));

        form.ChoosePosition(Position.Forward);
        var json = JsonSerializer.Serialize(form.ToRequest(), ApiJson.Options);

        Assert.Equal(
            """{"preferredPosition":"Forward","side":"Left","secondaryPosition":null,"answers":{"Pace":1,"Shooting":2,"Passing":3,"Technique":4,"Defending":1,"Frequency":2,"TeamHistory":3}}""",
            json);
    }

    [Theory]
    [InlineData(0, 0, "Ağırlıklı ortalama 4,2 · düzeltme yok → 4")]
    [InlineData(0, 0.25, "Ağırlıklı ortalama 4,2 · takım geçmişi +0,25 → 4")]
    [InlineData(-0.25, 0, "Ağırlıklı ortalama 4,2 · ayda 1'den az oynuyorsun −0,25 → 4")]
    [InlineData(0.25, 0.25, "Ağırlıklı ortalama 4,2 · haftada 2+ oynuyorsun +0,25 · takım geçmişi +0,25 → 5")]
    public void Summary_SaysWhatMovedTheLevel(double frequency, double team, string expected)
    {
        var calculation = new AssessmentCalculation(4.2m, (decimal)frequency, (decimal)team);

        Assert.Equal(expected, AssessmentText.Summary(calculation, expected[^1] - '0'));
    }

    [Theory]
    [InlineData(Position.Forward, PlayingSide.Right, "Forvet · sağ")]
    [InlineData(Position.Defender, PlayingSide.Any, "Defans")]
    [InlineData(Position.Goalkeeper, PlayingSide.Left, "Kaleci")]
    public void LineText(Position position, PlayingSide side, string expected) =>
        Assert.Equal(expected, AssessmentQuestions.LineText(position, side));

    [Fact]
    public void EveryQuestionHasItsOptions_TeamHistoryThree()
    {
        Assert.Equal(8, AssessmentQuestions.All.Count);
        Assert.All(AssessmentQuestions.All.Where(q => q.Question != AssessmentQuestion.TeamHistory), q => Assert.Equal(4, q.Options.Count));
        Assert.Equal(3, AssessmentQuestions.Of(AssessmentQuestion.TeamHistory).Options.Count);
    }
}
