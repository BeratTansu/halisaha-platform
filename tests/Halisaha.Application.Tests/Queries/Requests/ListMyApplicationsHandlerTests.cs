using Halisaha.Application.Queries.Requests;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Queries.Requests;

/// <summary>Başvurularım (Dilim 10): davetlerle aynı hesap, ama başvuru listesi istenir, davet listesi değil.</summary>
public class ListMyApplicationsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Mert = Guid.NewGuid();

    [Fact]
    public async Task AsksForApplications_NotInvitations_AndComputesStateForNow()
    {
        var queries = new FakeMatchRequestQueries();
        queries.MyApplications.Add(Row(capacity: 14, roster: 5));
        queries.MyApplications.Add(Row(capacity: 10, roster: 10));
        queries.MyInvitations.Add(Row(capacity: 14, roster: 1)); // gelmemeli

        var list = await new ListMyApplicationsHandler(queries, new FixedTimeProvider(Now)).HandleAsync(new ListMyApplicationsQuery(Mert), CancellationToken.None);

        Assert.Equal((Mert, RequestType.Application, Now), queries.ReceivedMyPendingQuery);
        Assert.Equal([(MatchState.Open, 9), (MatchState.Full, 0)], list.Select(a => (a.State, a.MissingPlayers)));
    }

    [Fact]
    public async Task EmptyActor_IsAProgrammingError()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new ListMyApplicationsHandler(new FakeMatchRequestQueries(), new FixedTimeProvider(Now)).HandleAsync(new ListMyApplicationsQuery(Guid.Empty), CancellationToken.None));
    }

    private static MyRequestRow Row(int capacity, int roster) =>
        new(Guid.NewGuid(), Guid.NewGuid(), MatchStatus.Open, Now.AddDays(1), capacity, 0, roster, "Arena", "Kadıköy", "Ahmet Y.", Now.AddHours(-1));
}
