using Halisaha.Application.Queries.Players;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;

namespace Halisaha.Application.Tests.Queries.Players;

public class FindPlayerByCodeHandlerTests
{
    private readonly FakeUserQueries _users = new();

    [Fact]
    public async Task TheTypedCodeIsNormalized_ThenLookedUpExactly()
    {
        var mert = new PlayerLookupResult(Guid.NewGuid(), "Mert K.", Position.Forward);
        _users.PlayersByCode["7K2Q9MXA"] = mert;

        var found = await new FindPlayerByCodeHandler(_users).HandleAsync(new FindPlayerByCodeQuery("hs-7k2q 9mxa"), CancellationToken.None);

        Assert.Equal(mert, found);
        Assert.Equal("7K2Q9MXA", _users.ReceivedCode);
    }

    [Fact]
    public async Task ABadCode_Is400_WithoutTouchingTheDatabase_AndAnUnknownOneIs404()
    {
        var invalid = await Assert.ThrowsAsync<DomainException>(() =>
            new FindPlayerByCodeHandler(_users).HandleAsync(new FindPlayerByCodeQuery("mert"), CancellationToken.None));
        Assert.Null(_users.ReceivedCode);

        var unknown = await Assert.ThrowsAsync<DomainException>(() =>
            new FindPlayerByCodeHandler(_users).HandleAsync(new FindPlayerByCodeQuery("HS-2222-2222"), CancellationToken.None));

        Assert.Equal(
            (("player.invalid_code", DomainErrorKind.Validation), ("player.not_found", DomainErrorKind.NotFound)),
            ((invalid.Code, invalid.Kind), (unknown.Code, unknown.Kind)));
    }
}
