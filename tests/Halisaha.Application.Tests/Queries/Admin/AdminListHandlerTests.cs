using FluentValidation;
using Halisaha.Application.Commands.Friends;
using Halisaha.Application.Queries.Admin;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Admin;

/// <summary>Dilim 36b: üyeler, maçlar ve işlem kaydının sayfalaması, varsayılanları ve sınırları.</summary>
public class AdminListHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 25, 12, 0, 0, TimeSpan.Zero);
    private readonly FakeAdminQueries _queries = new();

    [Theory]
    [InlineData(null, 42)]
    [InlineData(AdminMemberStatus.Active, 40)]
    [InlineData(AdminMemberStatus.Suspended, 2)]
    public async Task Members_TotalFollowsTheChosenTab(AdminMemberStatus? status, int total)
    {
        var list = await Members(new ListAdminMembersQuery(" mert  kaya ", status, null, 3, 10));

        Assert.Equal((total, 3, 10), (list.Total, list.Page, list.PageSize));
        Assert.Equal(["mert", "kaya"], _queries.MemberFilter!.Words);
        Assert.Equal((AdminMemberSort.Newest, 20, 10), (_queries.MemberFilter.Sort, _queries.MemberFilter.Skip, _queries.MemberFilter.Take));
    }

    [Theory]
    [InlineData(null, 5)] // varsayılan: yaklaşanlar
    [InlineData(AdminMatchWhen.Past, 70)]
    [InlineData(AdminMatchWhen.Cancelled, 1)]
    public async Task Matches_TotalFollowsTheChosenTab(AdminMatchWhen? when, int total)
    {
        var list = await Matches(new ListAdminMatchesQuery(null, when, null, null, null, null));

        Assert.Equal((total, when ?? AdminMatchWhen.Upcoming), (list.Total, _queries.MatchFilter!.When));
    }

    [Theory]
    [InlineData(MatchStatus.Open, 1, 13, MatchState.Open)]
    [InlineData(MatchStatus.Open, 1, 14, MatchState.Full)]
    [InlineData(MatchStatus.Open, -1, 14, MatchState.Started)]
    [InlineData(MatchStatus.Cancelled, 1, 14, MatchState.Cancelled)]
    public async Task Matches_StateComesFromTheSameRuleAsThePlayersPage(MatchStatus status, int hours, int filled, MatchState expected)
    {
        _queries.Matches.Add(new AdminMatchRow(
            Guid.NewGuid(), Now.AddHours(hours), MatchType.Mixed, status, 14, filled - 2, 2, 7, "Arena", true, "Kadıköy", Guid.NewGuid(), "Ahmet Yılmaz", false));

        var row = Assert.Single((await Matches(new ListAdminMatchesQuery(null, null, null, null, null, null))).Items);

        Assert.Equal((expected, filled), (row.State, row.Filled));
    }

    [Fact]
    public async Task BadPagesAre400_AndUnknownRowsAre404()
    {
        await Assert.ThrowsAsync<ValidationException>(() => Members(new ListAdminMembersQuery(null, null, null, 0, null)));
        await Assert.ThrowsAsync<ValidationException>(() => Matches(new ListAdminMatchesQuery(new string('a', 101), null, null, null, null, null)));
        await Assert.ThrowsAsync<ValidationException>(() => new ListAdminActionsHandler(new ListAdminActionsQueryValidator(), new FakeAdminActionLog())
            .HandleAsync(new ListAdminActionsQuery(null, 1, 101), CancellationToken.None));

        Assert.Equal("player.not_found", (await Assert.ThrowsAsync<DomainException>(() => new GetAdminMemberHandler(_queries, new FixedTimeProvider(Now))
            .HandleAsync(new GetAdminMemberQuery(Guid.NewGuid()), CancellationToken.None))).Code);
        Assert.Equal("match.not_found", (await Assert.ThrowsAsync<DomainException>(() => new GetAdminMatchHandler(_queries, new FixedTimeProvider(Now))
            .HandleAsync(new GetAdminMatchQuery(Guid.NewGuid()), CancellationToken.None))).Code);
    }

    [Fact]
    public void EveryActionBelongsToExactlyOneGroup()
    {
        var venues = AdminActionGroups.TypesOf(AdminActionGroup.Venues);
        var members = AdminActionGroups.TypesOf(AdminActionGroup.Members);

        Assert.Empty(venues.Intersect(members));
        Assert.Equal(Enum.GetValues<AdminActionType>().Order(), venues.Concat(members).Order());
    }

    [Fact]
    public async Task ReviewingAReport_IsRecordedOnce()
    {
        var log = new CallLog();
        var unitOfWork = new FakeUnitOfWork(log);
        var (reports, actions) = (new FakeReportStore(), new FakeAdminActionLog(unitOfWork));
        var reported = Guid.NewGuid();
        var report = ReportPolicy.Create(Guid.NewGuid(), reported, ReportReason.Harassment, null, true, false, 0, Now, null);
        reports.Add(report);
        var handler = new ReviewReportHandler(reports, actions, unitOfWork, new FixedTimeProvider(Now));

        await handler.HandleAsync(new ReviewReportCommand(Guid.NewGuid(), report.Id), CancellationToken.None);
        await handler.HandleAsync(new ReviewReportCommand(Guid.NewGuid(), report.Id), CancellationToken.None);

        Assert.Equal((AdminActionType.ReportReviewed, (Guid?)reported), (Assert.Single(actions.Added).Type, actions.Added[0].UserId));
    }

    private Task<AdminMemberList> Members(ListAdminMembersQuery query) =>
        new ListAdminMembersHandler(new ListAdminMembersQueryValidator(), _queries).HandleAsync(query, CancellationToken.None);

    private Task<AdminMatchList> Matches(ListAdminMatchesQuery query) =>
        new ListAdminMatchesHandler(new ListAdminMatchesQueryValidator(), _queries, new FixedTimeProvider(Now)).HandleAsync(query, CancellationToken.None);
}
