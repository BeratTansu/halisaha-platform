using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Tests.Queries.Matches;

/// <summary>Puan sayfası: "geldi" olan puanlayan, "geldi" olan diğerlerini ve onlara verdiği puanı görür.</summary>
public class GetRatingSheetHandlerTests
{
    private static readonly Guid MatchId = Guid.NewGuid();
    private static readonly Guid Ahmet = Guid.NewGuid();
    private static readonly Guid Mert = Guid.NewGuid();
    private static readonly Guid Emre = Guid.NewGuid();
    private static readonly Guid Can = Guid.NewGuid();
    private static readonly Guid Selin = Guid.NewGuid();
    private static readonly DateTimeOffset CompletedAt = new(2026, 12, 3, 19, 0, 0, TimeSpan.Zero);

    private readonly FakeMatchQueries _queries = new() { AttendanceMatchId = MatchId };

    public GetRatingSheetHandlerTests()
    {
        _queries.RatingSheet = new MatchRatingSnapshot(MatchStatus.Completed, CompletedAt,
        [
            new RatingSheetRowResult(Ahmet, "Ahmet Y.", Position.Midfielder, true, Attendance.Present, 4),
            new RatingSheetRowResult(Mert, "Mert K.", Position.Forward, false, Attendance.Present, null),
            new RatingSheetRowResult(Emre, "Emre K.", Position.Defender, false, Attendance.Present, null),
            new RatingSheetRowResult(Can, "Can D.", Position.Defender, false, Attendance.Absent, null),
            new RatingSheetRowResult(Selin, "Selin A.", Position.Goalkeeper, false, Attendance.NotRecorded, null),
        ]);
    }

    [Fact]
    public async Task APresentPlayer_SeesTheOtherPresentPlayers_WithTheScoreHeGave()
    {
        var sheet = await Handle(Mert, CompletedAt.AddHours(1));

        Assert.True(sheet.CanRate);
        Assert.Equal(CompletedAt + MatchRules.RatingWindow, sheet.RatableUntil);
        Assert.Equal([(Ahmet, (int?)4), (Emre, null)], sheet.Players.Select(p => (p.PlayerId, p.MyScore))); // Can ve Selin yok, Mert kendisi yok
    }

    [Theory]
    [InlineData("gelmedi")]
    [InlineData("işaretlenmedi")]
    public async Task APlayerWhoIsNotPresent_GetsAnEmptySheet(string because)
    {
        var sheet = await Handle(because == "gelmedi" ? Can : Selin, CompletedAt.AddHours(1));

        Assert.False(sheet.CanRate, because);
        Assert.Empty(sheet.Players);
    }

    [Fact]
    public async Task AfterSevenDays_TheSheetStays_ButCanRateIsFalse()
    {
        var sheet = await Handle(Mert, CompletedAt + MatchRules.RatingWindow + TimeSpan.FromMinutes(1));

        Assert.False(sheet.CanRate);
        Assert.Equal(2, sheet.Players.Count);
    }

    [Fact]
    public async Task AMatchThatIsNotCompleted_HasNoWindow_AndNobodyToRate()
    {
        _queries.RatingSheet = _queries.RatingSheet! with
        {
            Status = MatchStatus.Open,
            CompletedAt = null,
            Players = [.. _queries.RatingSheet.Players.Select(p => p with { Attendance = Attendance.NotRecorded })],
        };

        var sheet = await Handle(Mert, CompletedAt);

        Assert.Equal((false, (DateTimeOffset?)null, 0), (sheet.CanRate, sheet.RatableUntil, sheet.Players.Count));
    }

    [Fact]
    public async Task AnOutsider_Is403_AndAnUnknownMatchIs404()
    {
        var outsider = await Assert.ThrowsAsync<DomainException>(() => Handle(Guid.NewGuid(), CompletedAt));
        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            new GetRatingSheetHandler(_queries, new FixedTimeProvider(CompletedAt)).HandleAsync(new GetRatingSheetQuery(Mert, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal(("rating.not_participant", "match.not_found"), (outsider.Code, unknown.Code));
    }

    private Task<RatingSheetResult> Handle(Guid actorId, DateTimeOffset now) =>
        new GetRatingSheetHandler(_queries, new FixedTimeProvider(now)).HandleAsync(new GetRatingSheetQuery(actorId, MatchId), CancellationToken.None);

    // Dilim 22 (N22-7): fotoğrafı olan maçta yalnızca kendi takımın; "az puan alan" önce (sayı cevaba çıkmaz), eşitse kadro
    // sırası. Her oyuncunun bu maçtaki rolü ve puanlanacak özellikleri; kaleciye yalnızca Kalecilik.
    [Fact]
    public async Task WithAPlayedLineup_OnlyYourTeam_LeastRatedFirst_WithTheirRoleAndAttributes()
    {
        var formation = new Formation(2, 1, 1);
        _queries.RatingSheet = new MatchRatingSnapshot(MatchStatus.Completed, CompletedAt,
        [
            new RatingSheetRowResult(Ahmet, "Ahmet Y.", Position.Midfielder, true, Attendance.Present, null, Team.A, Position.Goalkeeper, 0, 3),
            new RatingSheetRowResult(Mert, "Mert K.", Position.Forward, false, Attendance.Present, null, Team.A, Position.Forward, 0, 0),
            new RatingSheetRowResult(Emre, "Emre K.", Position.Defender, false, Attendance.Present, 4, Team.A, Position.Defender, 1, 1),
            new RatingSheetRowResult(Can, "Can D.", Position.Defender, false, Attendance.Present, null, Team.B, Position.Defender, 0, 0),
            new RatingSheetRowResult(Selin, "Selin A.", Position.Goalkeeper, false, Attendance.Present, null, Team.A, Position.Defender, 0, 1),
        ], HasPlayedLineup: true, formation, formation);

        var sheet = await Handle(Mert, CompletedAt.AddHours(1));

        Assert.Equal([Emre, Selin, Ahmet], sheet.Players.Select(p => p.PlayerId)); // Can B'de; Emre ile Selin 1'er (kadro sırası), Ahmet 3
        var emre = sheet.Players[0];
        Assert.Equal((Position.Defender, PlayingSide.Right, 1), (emre.PlayedLine!.Value, emre.PlayedSide!.Value, emre.PlayedOrder!.Value));
        Assert.Equal(PlayerAssessment.FieldAttributes, emre.Attributes);
        Assert.Equal([PlayerAttribute.Goalkeeping], sheet.Players[2].Attributes);
        Assert.Equal(PlayingSide.Center, sheet.Players[2].PlayedSide);
    }

    [Fact]
    public async Task WithoutAPlayedLineup_TheOldSheet_NoRoleNoAttributes()
    {
        var sheet = await Handle(Mert, CompletedAt.AddHours(1));

        Assert.All(sheet.Players, p => Assert.Equal((null, null, 0), (p.PlayedLine, p.PlayedSide, p.Attributes!.Count)));
    }


    // Dilim 22 (N22-8): MVP adayları iki takımdan "geldi" üyeler (sen hariç) ve +1'ler; oy verdiysen ya da açıklandıysa oy yok.
    [Fact]
    public async Task Mvp_CandidatesFromBothTeamsAndThePlusOnes_YouCanVoteOnceWithin48Hours()
    {
        var eren = Guid.NewGuid();
        var snapshot = _queries.RatingSheet! with { };
        _queries.RatingSheet = snapshot with { Guests = [new MvpGuestRow(eren, "Eren E."), new MvpGuestRow(Guid.NewGuid(), null)] };

        var sheet = await Handle(Mert, CompletedAt.AddHours(1));

        var mvp = sheet.Mvp!;
        Assert.True(mvp.CanVote);
        Assert.Equal(CompletedAt + MatchRules.MvpVotingWindow, mvp.VotableUntil);
        Assert.Equal("Ahmet Y.", mvp.OrganizerName);
        Assert.Equal([(Ahmet, null, "Ahmet Y."), (Emre, null, "Emre K."), (null, eren, "Eren E.")],
            mvp.Candidates.Take(3).Select(c => (c.PlayerId, c.GuestId, c.DisplayName)));
        Assert.Null(mvp.Candidates[3].DisplayName);
        Assert.Equal(4, mvp.Candidates.Count);

        _queries.RatingSheet = _queries.RatingSheet with { MyVotePlayerId = Emre };
        var voted = (await Handle(Mert, CompletedAt.AddHours(1))).Mvp!;
        Assert.False(voted.CanVote);
        Assert.Equal(Emre, voted.MyVote!.Value.PlayerId);

        _queries.RatingSheet = _queries.RatingSheet with { MyVotePlayerId = null, MvpRevealedAt = CompletedAt.AddHours(1) };
        Assert.False((await Handle(Mert, CompletedAt.AddHours(2))).Mvp!.CanVote);
        _queries.RatingSheet = _queries.RatingSheet with { MvpRevealedAt = null };
        Assert.False((await Handle(Mert, CompletedAt + MatchRules.MvpVotingWindow + TimeSpan.FromMinutes(1))).Mvp!.CanVote);
        Assert.True((await Handle(Mert, CompletedAt + MatchRules.MvpVotingWindow)).Mvp!.CanVote);

        var absent = (await Handle(Can, CompletedAt.AddHours(1))).Mvp!;
        Assert.False(absent.CanVote);
        Assert.Empty(absent.Candidates);
    }

}
