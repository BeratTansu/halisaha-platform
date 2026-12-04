using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Dilim 13: the match page's buttons. The main test binds <see cref="ViewerActions"/> to the commands: for every match state and
/// every way Mert can stand to the match, an action is offered exactly when the command (RequestPolicy, Match.Withdraw) would accept it.
/// </summary>
public class ViewerActionsTests
{
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid RequestId = Guid.Parse("44444444-4444-4444-4444-444444444444");

    public enum Stage { Open, Full, Started, WithoutResult, Cancelled, Completed }

    public enum Setup
    {
        Stranger, Organizer, Participant, PendingApplication, PendingInvitation, RejectedApplication, DeclinedInvitation,
        WithdrawnApplication,
    }

    public static TheoryData<Stage, Setup> Every()
    {
        var data = new TheoryData<Stage, Setup>();
        foreach (var stage in Enum.GetValues<Stage>())
        {
            foreach (var setup in Enum.GetValues<Setup>())
            {
                data.Add(stage, setup);
            }
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Every))]
    public void EveryOfferedAction_IsOneTheCommandAccepts_AndNoAcceptedActionIsHidden(Stage stage, Setup setup)
    {
        var offered = Offered(stage, setup);

        var accepted = new List<ViewerAction>();
        if (Accepts(stage, setup, s => RequestPolicy.Apply(s.Match, s.Viewer, s.History, s.At)))
        {
            accepted.Add(ViewerAction.Apply);
        }

        if (Accepts(stage, setup, s => RequestPolicy.Withdraw(s.Match, s.Pending(RequestType.Application)!, s.Viewer, s.At),
                s => s.Pending(RequestType.Application) is not null))
        {
            accepted.Add(ViewerAction.Withdraw);
        }

        if (Accepts(stage, setup, s => s.Match.Withdraw(s.Viewer, s.At)))
        {
            accepted.Add(ViewerAction.Leave);
        }

        if (Accepts(stage, setup, s => RequestPolicy.Accept(s.Match, s.Pending(RequestType.Invitation)!, s.Viewer, s.At),
                s => s.Pending(RequestType.Invitation) is not null))
        {
            accepted.Add(ViewerAction.AcceptInvitation);
        }

        if (Accepts(stage, setup, s => RequestPolicy.Reject(s.Match, s.Pending(RequestType.Invitation)!, s.Viewer, s.At),
                s => s.Pending(RequestType.Invitation) is not null))
        {
            accepted.Add(ViewerAction.DeclineInvitation);
        }

        Assert.Equal(accepted.Order(), offered.Order());
    }

    [Fact]
    public void TheMatrix_IsNotTrivial() // sabotaj güvencesi: her eylem en az bir hücrede sunuluyor
    {
        var all = Every().SelectMany(row => Offered((Stage)row[0], (Setup)row[1])).Distinct().Order();

        Assert.Equal(Enum.GetValues<ViewerAction>().Order(), all);
    }

    [Theory]
    [InlineData(Setup.Stranger, ViewerRelation.None)]
    [InlineData(Setup.Organizer, ViewerRelation.Organizer)]
    [InlineData(Setup.Participant, ViewerRelation.Participant)]
    [InlineData(Setup.PendingApplication, ViewerRelation.Applicant)]
    [InlineData(Setup.PendingInvitation, ViewerRelation.Invited)]
    [InlineData(Setup.RejectedApplication, ViewerRelation.Rejected)]
    [InlineData(Setup.DeclinedInvitation, ViewerRelation.None)] // daveti reddeden yine başvurabilir: yalnızca aynı yöndeki ret bağlar
    [InlineData(Setup.WithdrawnApplication, ViewerRelation.None)]
    public void Relation(Setup setup, ViewerRelation expected) =>
        Assert.Equal(expected, ViewerActions.RelationOf(Facts(Build(Stage.Open, setup))));

    [Fact]
    public void TheOrganizer_IsOrganizer_NotParticipant_ThoughOnTheRoster() =>
        Assert.Equal(ViewerRelation.Organizer, ViewerActions.RelationOf(new ViewerFacts(true, true, null, false)));

    [Theory]
    [InlineData(RequestType.Invitation, ViewerRelation.Invited)]
    [InlineData(RequestType.Application, ViewerRelation.Applicant)]
    public void APendingRequest_BeatsAnOldRejection_AndItsIdIsReturned(RequestType type, ViewerRelation expected)
    {
        var viewer = ViewerActions.For(MatchState.Open, new ViewerFacts(false, false, new PendingRequestFact(RequestId, type), true), hasProfile: true);

        Assert.Equal((expected, RequestId), (viewer.Relation, viewer.RequestId));
    }

    [Theory]
    [InlineData(ViewerRelation.None)]
    [InlineData(ViewerRelation.Participant)]
    [InlineData(ViewerRelation.Rejected)]
    public void OnlyAPendingRequest_HasARequestId(ViewerRelation relation)
    {
        var facts = relation switch
        {
            ViewerRelation.Participant => new ViewerFacts(false, true, null, false),
            ViewerRelation.Rejected => new ViewerFacts(false, false, null, true),
            _ => new ViewerFacts(false, false, null, false),
        };

        Assert.Null(ViewerActions.For(MatchState.Open, facts, hasProfile: true).RequestId);
    }

    [Fact]
    public void WithoutAPlayerProfile_NothingCanBeDone() // admin: profili yok, başvuramaz (iş kuralı 16)
    {
        var viewer = ViewerActions.For(MatchState.Open, new ViewerFacts(false, false, null, false), hasProfile: false);

        Assert.Equal((ViewerRelation.None, 0), (viewer.Relation, viewer.Actions.Count));
    }

    // ---- Senaryo kurulumu ----

    private sealed record Scenario(Match Match, Guid Viewer, List<MatchRequest> History, DateTimeOffset At)
    {
        public MatchRequest? Pending(RequestType type) =>
            History.SingleOrDefault(r => r.Status == RequestStatus.Pending && r.Type == type);
    }

    private static IEnumerable<ViewerAction> Offered(Stage stage, Setup setup)
    {
        var scenario = Build(stage, setup);
        var state = scenario.Match.StateAt(scenario.At);
        Assert.Equal(stage.ToString(), state.ToString()); // kurulum istenen durumu üretti mi?

        return ViewerActions.For(state, Facts(scenario), hasProfile: true).Actions;
    }

    /// <summary>Komut taze bir senaryoda çalıştırılır (komutlar değiştirir); DomainException "kabul etmedi" demektir.</summary>
    private static bool Accepts(Stage stage, Setup setup, Action<Scenario> command, Func<Scenario, bool>? applicable = null)
    {
        var scenario = Build(stage, setup);
        if (applicable is not null && !applicable(scenario))
        {
            return false;
        }

        try
        {
            command(scenario);
            return true;
        }
        catch (DomainException)
        {
            return false;
        }
    }

    /// <summary>Sorgunun SQL'de okuduğu gerçeklerin entity'den okunmuş hâli.</summary>
    private static ViewerFacts Facts(Scenario s)
    {
        var pending = s.History.SingleOrDefault(r => r.Status == RequestStatus.Pending);
        return new ViewerFacts(
            s.Match.IsOrganizer(s.Viewer),
            s.Match.IsParticipant(s.Viewer),
            pending is null ? null : new PendingRequestFact(pending.Id, pending.Type),
            s.History.Any(r => r.Type == RequestType.Application && r.Status == RequestStatus.Rejected));
    }

    private static Scenario Build(Stage stage, Setup setup)
    {
        var now = TestData.Now;

        // Dolu maç: 4 kişilik, 2 dışarıdan + organizatör + bir kişi (Mert kadrodaysa o, değilse Emre).
        var match = stage == Stage.Full ? TestData.OpenMatch(capacity: 4, externalPlayerCount: 2) : TestData.OpenMatch();
        var viewer = setup == Setup.Organizer ? TestData.Organizer : Mert;
        var history = new List<MatchRequest>();

        if (setup == Setup.Participant)
        {
            match.AddParticipant(Mert, now);
        }
        else if (stage == Stage.Full)
        {
            match.AddParticipant(TestData.Emre, now);
        }

        switch (setup)
        {
            case Setup.PendingApplication:
                history.Add(new MatchRequest(match.Id, Mert, RequestType.Application, now));
                break;
            case Setup.PendingInvitation:
                history.Add(new MatchRequest(match.Id, Mert, RequestType.Invitation, now));
                break;
            case Setup.RejectedApplication:
                history.Add(Closed(new MatchRequest(match.Id, Mert, RequestType.Application, now), r => r.MarkRejected(now)));
                break;
            case Setup.DeclinedInvitation:
                history.Add(Closed(new MatchRequest(match.Id, Mert, RequestType.Invitation, now), r => r.MarkRejected(now)));
                break;
            case Setup.WithdrawnApplication:
                history.Add(Closed(new MatchRequest(match.Id, Mert, RequestType.Application, now), r => r.MarkWithdrawn(now)));
                break;
        }

        var at = now;
        switch (stage)
        {
            case Stage.Started:
                at = TestData.StartsAt;
                break;
            case Stage.WithoutResult:
                at = TestData.StartsAt + MatchRules.CompletionWindow + TestData.Tick;
                break;
            case Stage.Cancelled:
                match.Cancel(TestData.Organizer, now);
                break;
            case Stage.Completed:
                match.Complete(TestData.Organizer, TestData.CompletedAt);
                at = TestData.CompletedAt;
                break;
        }

        return new Scenario(match, viewer, history, at);
    }

    private static MatchRequest Closed(MatchRequest request, Action<MatchRequest> close)
    {
        close(request);
        return request;
    }
}
