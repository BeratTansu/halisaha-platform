using Halisaha.Application.Queries.Players;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Queries.Players;

public class ListTeammatesHandlerTests
{
    [Fact]
    public async Task AsksForTheActorsTeammates_WithTheListLimit()
    {
        var ahmet = Guid.NewGuid();
        var queries = new FakeTeammateQueries();
        queries.Teammates.Add(new TeammateResult(Guid.NewGuid(), "Mert K.", Position.Forward, 2, DateTimeOffset.UnixEpoch));

        var list = await new ListTeammatesHandler(queries).HandleAsync(new ListTeammatesQuery(ahmet), CancellationToken.None);

        Assert.Equal((ahmet, ListTeammatesHandler.MaxTeammates), queries.Received);
        Assert.Equal("Mert K.", Assert.Single(list).DisplayName);
    }

    [Fact]
    public async Task EmptyActor_IsAProgrammingError()
    {
        var queries = new FakeTeammateQueries();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            new ListTeammatesHandler(queries).HandleAsync(new ListTeammatesQuery(Guid.Empty), CancellationToken.None));

        Assert.Null(queries.Received);
    }
}
