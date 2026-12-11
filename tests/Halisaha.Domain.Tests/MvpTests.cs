using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>
/// Maçın oyuncusu (Dilim 22, N22-8). Ahmet organizatör; Mert, Emre, Can \"geldi\"; Selin \"gelmedi\"; iki +1 (biri \"Eren E.\").
/// </summary>
public class MvpTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly Guid Mert = TestData.Mert;
    private static readonly Guid Emre = TestData.Emre;
    private static readonly Guid Can = Guid.Parse("44444444-4444-4444-4444-444444444444");
    private static readonly Guid Selin = Guid.Parse("55555555-5555-5555-5555-555555555555");
    private static readonly DateTimeOffset VotedAt = TestData.CompletedAt.AddHours(1);
    private static readonly DateTimeOffset Deadline = TestData.CompletedAt + MatchRules.MvpVotingWindow;

    private static Match Played()
    {
        var match = Match.Create(Ahmet, 1, MatchType.Mixed, TestData.StartsAt, 14,
            [new GuestEntry(null, "Eren Er", null), GuestEntry.Anonymous], null, TestData.Now);
        foreach (var player in new[] { Mert, Emre, Can, Selin })
        {
            match.AddParticipant(player, TestData.Now);
        }

        match.Complete(Ahmet, TestData.CompletedAt);
        foreach (var player in new[] { Mert, Emre, Can })
        {
            match.RecordAttendance(Ahmet, player, Attendance.Present, TestData.CompletedAt);
        }

        match.RecordAttendance(Ahmet, Selin, Attendance.Absent, TestData.CompletedAt);
        return match;
    }

    private static MvpCandidate Member(Guid id) => new(id, null);

    private static MvpCandidate Guest(Match match, int ordinal) => new(null, match.Guests.Single(g => g.Ordinal == ordinal).Id);

    private static List<MvpVote> Votes(Match match, params (Guid Voter, MvpCandidate Candidate)[] votes)
    {
        var list = new List<MvpVote>();
        foreach (var (voter, candidate) in votes)
        {
            list.Add(MvpPolicy.Vote(match, voter, candidate, list, VotedAt));
        }

        return list;
    }

    private static string Fails(Action action) => Assert.Throws<DomainException>(action).Code;

    // ---- Oy ----

    [Fact]
    public void Vote_ForAPresentMemberOrAPlusOne_FromEitherTeam()
    {
        var match = Played();

        var votes = Votes(match, (Mert, Member(Emre)), (Emre, Guest(match, 1)));

        Assert.Equal([(Mert, (Guid?)Emre, (Guid?)null), (Emre, null, match.Guests.Single(g => g.Ordinal == 1).Id)],
            votes.Select(v => (v.VoterId, v.CandidatePlayerId, v.CandidateGuestId)));
    }

    [Fact]
    public void Vote_ShapeErrors_Are400()
    {
        var match = Played();

        Assert.Equal("mvp.self_vote", Fails(() => MvpPolicy.Vote(match, Mert, Member(Mert), [], VotedAt)));
        Assert.Equal("mvp.invalid_candidate", Fails(() => MvpPolicy.Vote(match, Mert, new MvpCandidate(Emre, Guid.NewGuid()), [], VotedAt)));
        Assert.Equal("mvp.invalid_candidate", Fails(() => MvpPolicy.Vote(match, Mert, new MvpCandidate(null, null), [], VotedAt)));
    }

    [Fact]
    public void Vote_WhoWhenWhat()
    {
        var match = Played();

        Assert.Equal("mvp.not_participant", Fails(() => MvpPolicy.Vote(match, Guid.NewGuid(), Member(Emre), [], VotedAt)));
        Assert.Equal("mvp.match_not_completed", Fails(() => MvpPolicy.Vote(TestData.OpenMatch(), Ahmet, Member(Mert), [], VotedAt)));
        Assert.Equal("mvp.voting_closed", Fails(() => MvpPolicy.Vote(match, Mert, Member(Emre), [], Deadline + TestData.Tick)));
        Assert.Equal("mvp.voter_not_present", Fails(() => MvpPolicy.Vote(match, Selin, Member(Emre), [], VotedAt)));
        Assert.Equal("mvp.candidate_not_present", Fails(() => MvpPolicy.Vote(match, Mert, Member(Selin), [], VotedAt)));
        Assert.Equal("mvp.candidate_not_present", Fails(() => MvpPolicy.Vote(match, Mert, new MvpCandidate(null, Guid.NewGuid()), [], VotedAt)));
        var first = Votes(match, (Mert, Member(Emre)));
        Assert.Equal("mvp.already_voted", Fails(() => MvpPolicy.Vote(match, Mert, Member(Can), first, VotedAt)));
        Assert.Equal(Mert, MvpPolicy.Vote(match, Mert, Member(Emre), [], Deadline).VoterId); // son an hâlâ açık
    }

    [Fact]
    public void Vote_AfterTheResult_IsClosed()
    {
        var match = Played();
        var votes = Votes(match, (Ahmet, Member(Emre)), (Mert, Member(Emre)), (Emre, Member(Mert)));
        Assert.False(match.RevealMvp(votes, VotedAt)); // Can oy vermedi
        votes.Add(MvpPolicy.Vote(match, Can, Member(Emre), votes, VotedAt));
        Assert.True(match.RevealMvp(votes, VotedAt));

        Assert.Equal("mvp.voting_closed", Fails(() => MvpPolicy.Vote(match, Mert, Member(Can), [], VotedAt)));
    }

    // ---- Sonuç ----

    [Fact]
    public void Reveal_WhenEveryPresentMemberVoted_MostVotesWins_AndTheWinnerIsTold()
    {
        var match = Played();
        var votes = Votes(match, (Ahmet, Member(Emre)), (Mert, Member(Emre)), (Emre, Member(Mert)), (Can, Member(Emre)));
        match.TakeNotifications();

        Assert.True(match.RevealMvp(votes, VotedAt));

        Assert.Equal(VotedAt, match.MvpRevealedAt);
        Assert.Equal(Emre, Assert.Single(match.Mvps).PlayerId);
        var told = Assert.Single(match.TakeNotifications());
        Assert.Equal((NotificationType.MvpAwarded, Emre, (Guid?)null), (told.Type, told.RecipientUserId, told.ActorUserId));
    }

    [Fact]
    public void Reveal_BeforeTheWindowEnds_WithSomeoneMissing_DoesNothing_AfterItEndsItDoes()
    {
        var match = Played();
        var votes = Votes(match, (Ahmet, Member(Emre)), (Mert, Member(Emre)), (Emre, Member(Mert)));

        Assert.False(match.RevealMvp(votes, Deadline));
        Assert.Null(match.MvpRevealedAt);
        Assert.True(match.RevealMvp(votes, Deadline + TestData.Tick));
        Assert.Equal(Emre, Assert.Single(match.Mvps).PlayerId);
    }

    [Fact]
    public void Reveal_HappensOnce()
    {
        var match = Played();
        var votes = Votes(match, (Ahmet, Member(Emre)), (Mert, Member(Emre)), (Emre, Member(Mert)), (Can, Member(Emre)));
        match.RevealMvp(votes, VotedAt);
        match.TakeNotifications();

        Assert.False(match.RevealMvp(votes, Deadline + TestData.Tick));

        Assert.Single(match.Mvps);
        Assert.Empty(match.TakeNotifications());
        Assert.Equal(VotedAt, match.MvpRevealedAt);
    }

    [Fact]
    public void Reveal_WithFewerThanThreeVotes_HasNoMvp_ButIsAnnounced()
    {
        var match = Played();
        var votes = Votes(match, (Mert, Member(Emre)), (Emre, Member(Mert)));
        match.TakeNotifications();

        Assert.True(match.RevealMvp(votes, Deadline + TestData.Tick));

        Assert.Empty(match.Mvps);
        Assert.NotNull(match.MvpRevealedAt);
        Assert.Empty(match.TakeNotifications());
    }

    [Fact]
    public void Reveal_APlusOneCanWin_WithoutANotification()
    {
        var match = Played();
        var eren = Guest(match, 1);
        var votes = Votes(match, (Ahmet, eren), (Mert, eren), (Emre, Member(Can)), (Can, Member(Mert))); // Eren 2
        match.TakeNotifications();

        Assert.True(match.RevealMvp(votes, VotedAt));

        Assert.Equal(eren.GuestId, Assert.Single(match.Mvps).GuestId);
        Assert.Empty(match.TakeNotifications()); // +1 üye değil: bildirim yok
    }

    [Fact]
    public void Reveal_ATie_IsShared()
    {
        var match = Played();
        var eren = Guest(match, 1);
        var votes = Votes(match, (Ahmet, eren), (Mert, Member(Can)), (Emre, Member(Can)), (Can, eren)); // Eren 2, Can 2
        match.TakeNotifications();

        Assert.True(match.RevealMvp(votes, VotedAt));

        Assert.Equal(2, match.Mvps.Count);
        Assert.Contains(match.Mvps, m => m.GuestId == eren.GuestId);
        Assert.Contains(match.Mvps, m => m.PlayerId == Can);
        Assert.Equal(Can, Assert.Single(match.TakeNotifications()).RecipientUserId);
    }

    [Fact]
    public void Reveal_CountsOnlyVotesOfPlayersStillPresent()
    {
        var match = Played();
        var votes = Votes(match, (Ahmet, Member(Emre)), (Mert, Member(Emre)), (Emre, Member(Mert)), (Can, Member(Mert)));
        // Yoklama düzeltilir: Can aslında gelmemiş. Onun oyu sayılmaz; Mert'in oyu ve Emre'nin oyu kalır.
        match.RecordAttendance(Ahmet, Can, Attendance.Absent, VotedAt);

        Assert.Equal(3, MvpPolicy.Counted(match, votes).Count);
        Assert.True(match.RevealMvp(votes, VotedAt)); // kalan üç \"geldi\" oy verdi
        Assert.Equal(Emre, Assert.Single(match.Mvps).PlayerId);
    }

    // ---- Kadroda sayı tercihi ----

    [Fact]
    public void MatchRecord_IsHiddenByDefault_TheOwnerShowsIt_AndDeletionHidesIt()
    {
        var profile = new PlayerProfile(Mert, Position.Forward, 34023);
        Assert.False(profile.ShowMatchRecord);

        profile.SetMatchRecordVisibility(true);
        Assert.True(profile.ShowMatchRecord);

        profile.MarkDeleted(TestData.Now);
        Assert.False(profile.ShowMatchRecord);
        Assert.Equal("profile.deleted", Fails(() => profile.SetMatchRecordVisibility(true)));
    }
}
