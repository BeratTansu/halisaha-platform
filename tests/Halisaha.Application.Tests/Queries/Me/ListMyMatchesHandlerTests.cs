using FluentValidation;
using Halisaha.Application.Queries.Me;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Queries.Me;

/// <summary>
/// Maçlarım (Dilim 10): sekme seçimi, sayfalama (+1 satırla "devamı var"), satırın türü (organizatör, oyuncu, kaçırılan
/// davet), saklanan gerçeklerden saatle hesaplanan durum ve eksik oyuncu.
/// </summary>
public class ListMyMatchesHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Mert = Guid.NewGuid();

    private readonly FakeMyMatchQueries _queries = new();

    [Fact]
    public async Task WithoutWhen_ListsUpcoming_FirstPageOfTwenty_AskingForOneMore()
    {
        _queries.Upcoming.Add(Row(MatchStatus.Open, Now.AddDays(1)));

        var result = await Handle(new ListMyMatchesQuery(Mert, null, null, null));

        Assert.Equal(("upcoming", Mert, Now, 0, 21), _queries.Received);
        Assert.Equal((1, 20, false), (result.Page, result.PageSize, result.HasMore));
        Assert.Single(result.Items);
    }

    [Fact]
    public async Task Past_ListsPast_AndSkipsWholePages()
    {
        var result = await Handle(new ListMyMatchesQuery(Mert, MyMatchesWhen.Past, 3, 5));

        Assert.Equal(("past", Mert, Now, 10, 6), _queries.Received);
        Assert.Equal((3, 5), (result.Page, result.PageSize));
    }

    [Fact]
    public async Task TheExtraRow_MeansAnotherPage_AndIsNotShown()
    {
        for (var i = 0; i < 3; i++)
        {
            _queries.Upcoming.Add(Row(MatchStatus.Open, Now.AddDays(i + 1)));
        }

        var first = await Handle(new ListMyMatchesQuery(Mert, MyMatchesWhen.Upcoming, 1, 2));
        var second = await Handle(new ListMyMatchesQuery(Mert, MyMatchesWhen.Upcoming, 2, 2));

        Assert.Equal((2, true), (first.Items.Count, first.HasMore));
        Assert.Equal((1, false), (second.Items.Count, second.HasMore));
    }

    [Fact]
    public async Task EachRowGetsItsKind_StateAndMissingPlayers_ComputedForNow()
    {
        _queries.Past.Add(Row(MatchStatus.Completed, Now.AddDays(-1), isOrganizer: true, attendance: Attendance.Present));
        _queries.Past.Add(Row(MatchStatus.Completed, Now.AddDays(-2), attendance: Attendance.Absent));
        _queries.Past.Add(Row(MatchStatus.Open, Now.AddDays(-3), missed: true)); // tamamlanmadı, pencere açık
        _queries.Past.Add(Row(MatchStatus.Open, Now.AddDays(-9), attendance: Attendance.NotRecorded)); // pencere kapandı
        _queries.Past.Add(Row(MatchStatus.Cancelled, Now.AddDays(2), attendance: Attendance.NotRecorded, roster: 16)); // gelecekte, iptal

        var result = await Handle(new ListMyMatchesQuery(Mert, MyMatchesWhen.Past, null, null));

        Assert.Equal(
            [
                (MyMatchKind.Organizer, MatchState.Completed, (Attendance?)Attendance.Present),
                (MyMatchKind.Player, MatchState.Completed, Attendance.Absent),
                (MyMatchKind.MissedInvitation, MatchState.Started, null),
                (MyMatchKind.Player, MatchState.WithoutResult, Attendance.NotRecorded),
                (MyMatchKind.Player, MatchState.Cancelled, Attendance.NotRecorded),
            ],
            result.Items.Select(i => (i.Kind, i.State, i.MyAttendance)));
        Assert.Equal([9, 9, 9, 9, 0], result.Items.Select(i => i.MissingPlayers)); // 14 - 5; fazla kadro -2 değil 0
    }

    [Fact]
    public async Task AMissedInvitation_IsMissed_EvenIfTheRowAlsoSaysOrganizer()
    {
        // Türün önceliği: "kaçırdın" satırı her zaman o, başka bir alan onu ezmesin.
        _queries.Past.Add(Row(MatchStatus.Open, Now.AddHours(-1), isOrganizer: true, missed: true));

        var only = Assert.Single((await Handle(new ListMyMatchesQuery(Mert, MyMatchesWhen.Past, null, null))).Items);

        Assert.Equal(MyMatchKind.MissedInvitation, only.Kind);
    }

    [Theory]
    [InlineData("Past", null, null)] // büyük harf: sözleşme küçük harf
    [InlineData("all", null, null)]
    [InlineData(null, 0, null)]
    [InlineData(null, 101, null)]
    [InlineData(null, null, 0)]
    [InlineData(null, null, 51)]
    public async Task BadWhenOrPaging_IsAValidationError_AndNothingIsQueried(string? when, int? page, int? pageSize)
    {
        await Assert.ThrowsAsync<ValidationException>(() => Handle(new ListMyMatchesQuery(Mert, when, page, pageSize)));

        Assert.Null(_queries.Received);
    }

    // ---- organizatörün bekleyen başvuruları (Dilim 14, Karar 3A) ----

    [Fact]
    public async Task PendingApplications_ArePassedOn_ForMyOpenAndFullMatches()
    {
        _queries.Upcoming.Add(Row(MatchStatus.Open, Now.AddDays(1), isOrganizer: true, pending: 2));
        _queries.Upcoming.Add(Row(MatchStatus.Open, Now.AddDays(2), isOrganizer: true, roster: 14, pending: 3)); // dolu: yer açılırsa kabul edilebilir

        var result = await Handle(new ListMyMatchesQuery(Mert, null, null, null));

        Assert.Equal([(MatchState.Open, 2), (MatchState.Full, 3)], result.Items.Select(i => (i.State, i.PendingApplications)));
    }

    [Theory]
    [InlineData(MatchStatus.Open, -1)] // başladı: bekleyen başvuruya artık cevap verilemez
    [InlineData(MatchStatus.Cancelled, 1)]
    public async Task PendingApplications_AreZero_WhenTheyCanNoLongerBeAnswered(MatchStatus status, int days)
    {
        _queries.Past.Add(Row(status, Now.AddDays(days), isOrganizer: true, pending: 2));

        var result = await Handle(new ListMyMatchesQuery(Mert, "past", null, null));

        Assert.Equal(0, Assert.Single(result.Items).PendingApplications);
    }

    [Fact]
    public async Task PendingApplications_AreZero_ForAPlayersRow_EvenIfTheQueryReportedSome()
    {
        _queries.Upcoming.Add(Row(MatchStatus.Open, Now.AddDays(1), isOrganizer: false, pending: 2));

        var result = await Handle(new ListMyMatchesQuery(Mert, null, null, null));

        Assert.Equal(0, Assert.Single(result.Items).PendingApplications);
    }

    [Fact]
    public async Task EmptyActor_IsAProgrammingError()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => Handle(new ListMyMatchesQuery(Guid.Empty, null, null, null)));
    }

    private Task<MyMatchesResult> Handle(ListMyMatchesQuery query) =>
        new ListMyMatchesHandler(new ListMyMatchesQueryValidator(), _queries, new FixedTimeProvider(Now)).HandleAsync(query, CancellationToken.None);

    private static MyMatchRow Row(
        MatchStatus status, DateTimeOffset startsAt, bool isOrganizer = false, bool missed = false, Attendance? attendance = null, int roster = 5,
        int pending = 0) =>
        new(Guid.NewGuid(), isOrganizer, missed, status, startsAt, 14, 0, roster, "Arena", "Kadıköy", "Ahmet Y.", attendance, pending);
}
