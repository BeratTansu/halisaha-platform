using Halisaha.Application.Queries.Requests;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Queries.Requests;

/// <summary>Gelen kutusu (Dilim 10): saklanan gerçeklerden görünen durum ve eksik oyuncu, saatle birlikte hesaplanır.</summary>
public class ListMyInvitationsHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Mert = Guid.NewGuid();

    [Fact]
    public async Task EachInvitationShowsItsMatchStateAndMissingPlayers_ForTheActorAndTheCurrentTime()
    {
        var queries = new FakeMatchRequestQueries();
        queries.MyInvitations.Add(Row(MatchStatus.Open, capacity: 14, external: 2, roster: 5)); // 7 eksik
        queries.MyInvitations.Add(Row(MatchStatus.Open, capacity: 10, external: 2, roster: 8)); // dolu
        queries.MyInvitations.Add(Row(MatchStatus.Cancelled, capacity: 10, external: 0, roster: 3));

        var list = await new ListMyInvitationsHandler(queries, new FixedTimeProvider(Now)).HandleAsync(new ListMyInvitationsQuery(Mert), CancellationToken.None);

        Assert.Equal((Mert, RequestType.Invitation, Now), queries.ReceivedMyPendingQuery);
        Assert.Equal(
            [(MatchState.Open, 7), (MatchState.Full, 0), (MatchState.Cancelled, 7)],
            list.Select(i => (i.State, i.MissingPlayers)));
    }

    [Fact]
    public async Task MissingPlayersIsNeverNegative()
    {
        // Kapasite kadronun altına düşürülemez, ama okuma bunu varsaymaz: eski bir veri -1 göstermesin.
        var queries = new FakeMatchRequestQueries();
        queries.MyInvitations.Add(Row(MatchStatus.Open, capacity: 10, external: 3, roster: 8));

        var only = Assert.Single(await new ListMyInvitationsHandler(queries, new FixedTimeProvider(Now)).HandleAsync(new ListMyInvitationsQuery(Mert), CancellationToken.None));

        Assert.Equal((MatchState.Full, 0), (only.State, only.MissingPlayers));
    }

    [Fact]
    public async Task EmptyActor_IsAProgrammingError()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            new ListMyInvitationsHandler(new FakeMatchRequestQueries(), new FixedTimeProvider(Now)).HandleAsync(new ListMyInvitationsQuery(Guid.Empty), CancellationToken.None));
    }

    private static MyRequestRow Row(MatchStatus status, int capacity, int external, int roster) =>
        new(Guid.NewGuid(), Guid.NewGuid(), status, Now.AddDays(1), capacity, external, roster, "Arena", "Kadıköy", "Ahmet Y.", Now.AddHours(-1));
}
