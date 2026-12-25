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

    // Completed* (Dilim 14): the page shows "Completed" in all three; what differs is which post-match window is still open.
    public enum Stage { Open, Full, Started, WithoutResult, Cancelled, Completed, CompletedAttendanceClosed, CompletedRatingClosed, CompletedStatsClosed }

    public enum Setup
    {
        Stranger, Organizer, Participant, PresentParticipant, PendingApplication, PendingInvitation, RejectedApplication,
        DeclinedInvitation, WithdrawnApplication, RemovedFromRoster, StrangerToUnlisted,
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

        // Dilim 14: the organizer's screen is offered exactly when one of its commands would run.
        if (Accepts(stage, setup, s => s.Match.UpdateCapacity(s.Viewer, s.Match.Capacity, s.Match.ExternalPlayerCount, s.At))
            || Accepts(stage, setup, s => s.Match.Cancel(s.Viewer, s.At))
            || Accepts(stage, setup, s => s.Match.Complete(s.Viewer, s.At))
            || Accepts(stage, setup, s => s.Match.RecordAttendance(s.Viewer, TestData.Emre, Attendance.Present, s.At),
                s => s.Match.IsParticipant(TestData.Emre))
            // Dilim 30: skor ve onay, yoklamadan uzun açık.
            || Accepts(stage, setup, s => StatsPolicy.EnterScore(s.Match, s.Viewer, new MatchScore(1, 0), s.At)))
        {
            accepted.Add(ViewerAction.Manage);
        }

        // Rating Emre, who is present in every completed stage: RatingPolicy's who and when for this viewer.
        if (Accepts(stage, setup, s => TestRatings.Rate(s.Match, s.Viewer, TestData.Emre, 4, [], s.At),
                s => s.Match.IsParticipant(TestData.Emre)))
        {
            accepted.Add(ViewerAction.Rate);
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
        var viewer = ViewerActions.For(MatchState.Open, new ViewerFacts(false, false, new PendingRequestFact(RequestId, type), true), hasProfile: true, PostMatchWindows.Closed);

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

        Assert.Null(ViewerActions.For(MatchState.Open, facts, hasProfile: true, PostMatchWindows.Closed).RequestId);
    }

    [Fact]
    public void RemovedFromTheRoster_IsItsOwnRelation_WithNoButton_AndAnInvitationStillWins()
    {
        var removed = new ViewerFacts(false, false, null, ApplicationRejected: true, RemovedFromRoster: true);
        var reinvited = removed with { Pending = new PendingRequestFact(RequestId, RequestType.Invitation) };

        var viewer = ViewerActions.For(MatchState.Open, removed, hasProfile: true, PostMatchWindows.Closed);

        Assert.Equal((ViewerRelation.Removed, 0), (viewer.Relation, viewer.Actions.Count));
        Assert.Equal(ViewerRelation.Invited, ViewerActions.RelationOf(reinvited));
    }

    [Fact]
    public void WithoutAPlayerProfile_NothingCanBeDone() // admin: profili yok, başvuramaz (iş kuralı 16)
    {
        var viewer = ViewerActions.For(MatchState.Open, new ViewerFacts(false, false, null, false), hasProfile: false, PostMatchWindows.Closed);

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
        Assert.StartsWith(state.ToString(), stage.ToString()); // kurulum istenen durumu üretti mi?

        var windows = PostMatchWindows.Of(scenario.Match.Status, scenario.Match.CompletedAt, scenario.At);
        return ViewerActions.For(state, Facts(scenario), hasProfile: true, windows).Actions;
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
            s.History.Any(r => r.Type == RequestType.Application && r.Status == RequestStatus.Rejected),
            s.Match.ParticipationOf(s.Viewer)?.Attendance == Attendance.Present,
            s.History.Any(r => r.Status == RequestStatus.Removed),
            s.Match.IsListed);
    }

    private static Scenario Build(Stage stage, Setup setup)
    {
        var now = TestData.Now;

        // Dolu maç: 4 kişilik, 2 dışarıdan + organizatör + bir kişi (Mert kadrodaysa o, değilse Emre).
        var match = stage == Stage.Full ? TestData.OpenMatch(capacity: 4, externalPlayerCount: 2) : TestData.OpenMatch();
        var viewer = setup == Setup.Organizer ? TestData.Organizer : Mert;
        if (setup == Setup.StrangerToUnlisted) // Karar 42: takım maçı, boş yer ilanda değil
        {
            match.BelongTo(Guid.NewGuid());
        }

        var history = new List<MatchRequest>();

        if (setup is Setup.Participant or Setup.PresentParticipant)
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
            case Setup.RemovedFromRoster: // Dilim 16: kabul edildi, sonra organizatör kadrodan çıkardı
                history.Add(Closed(new MatchRequest(match.Id, Mert, RequestType.Application, now), r =>
                {
                    r.MarkAccepted(now);
                    r.MarkRemoved(now);
                }));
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
            case Stage.Completed or Stage.CompletedAttendanceClosed or Stage.CompletedRatingClosed or Stage.CompletedStatsClosed:
                // Emre plays and is marked present, so there is someone to rate and someone to mark.
                match.AddParticipant(TestData.Emre, now);
                match.CompleteAsOneTeam(TestData.Organizer, TestData.CompletedAt);
                match.RecordAttendance(TestData.Organizer, TestData.Emre, Attendance.Present, TestData.CompletedAt);
                if (setup == Setup.PresentParticipant)
                {
                    match.RecordAttendance(TestData.Organizer, Mert, Attendance.Present, TestData.CompletedAt);
                }

                at = stage switch
                {
                    Stage.CompletedAttendanceClosed => TestData.CompletedAt + MatchRules.AttendanceWindow + TestData.Tick,
                    Stage.CompletedRatingClosed => TestData.CompletedAt + MatchRules.RatingWindow + TestData.Tick,
                    Stage.CompletedStatsClosed => TestData.CompletedAt + MatchRules.StatsApprovalWindow + TestData.Tick,
                    _ => TestData.CompletedAt,
                };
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
