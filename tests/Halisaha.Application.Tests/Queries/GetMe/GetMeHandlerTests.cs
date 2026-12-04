using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Tests.Queries.GetMe;

public class GetMeHandlerTests
{
    private static readonly Guid ActorId = Guid.Parse("9e4c2a1b-6d3f-4b8a-a5c7-1f2e3d4c5b6a");

    private readonly FakeUserQueries _users = new();
    private readonly FakePlayerStatsQueries _stats = new();
    private readonly GetMeHandler _handler;

    public GetMeHandlerTests() => _handler = new GetMeHandler(_users, _stats);

    [Fact]
    public async Task ExistingPlayer_IsReturned_ForTheActorFromTheToken_WithHisOwnSummary()
    {
        var me = new MeResult(ActorId, "ahmet@example.com", "Ahmet", "Yılmaz", null, false, IsAdmin: false,
            new PlayerProfileSummary(Position.Forward, 3, new LocationSummary(34001, "Adalar"), new LocationSummary(34, "İstanbul"), "7K2Q9MXA", null));
        _users.Result = me;
        _stats.Snapshots[ActorId] = new PlayerStatsSnapshot(3, 3.75, [Attendance.Present, Attendance.Present]);

        var result = await _handler.HandleAsync(new GetMeQuery(ActorId), CancellationToken.None);

        Assert.Equal(me with { Profile = me.Profile! with { Stats = result.Profile!.Stats } }, result);
        Assert.Equal(ActorId, _users.ReceivedUserId);
        Assert.Equal([ActorId], _stats.ReceivedIds!);
        // 3 puan eşiği tutuyor (3,75 → 3,8); 2 maç güvenilirlik için az: kendisi de görmez (G4 eşiği herkese aynı).
        Assert.Equal(new PlayerStatsSummary(new RatingSummary(3.8, 3), null), result.Profile.Stats);
    }

    [Fact]
    public async Task Admin_WithoutAProfile_HasNoSummary_AndStatsAreNotQueried()
    {
        _users.Result = new MeResult(ActorId, "admin@example.com", "Ada", "Admin", null, false, IsAdmin: true, null);

        var result = await _handler.HandleAsync(new GetMeQuery(ActorId), CancellationToken.None);

        Assert.Null(result.Profile);
        Assert.Equal(0, _stats.Calls);
    }

    [Fact]
    public async Task MissingUser_Is401Unauthenticated_Not404()
    {
        // Auth sözleşmesi (Karar 11): token geçerli ama sahibi yok -> "seni tanıyamıyorum", istemci oturumu kapatır.
        _users.Result = null;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            _handler.HandleAsync(new GetMeQuery(ActorId), CancellationToken.None));

        Assert.Equal(DomainErrorKind.Unauthenticated, exception.Kind);
        Assert.Equal("auth.unauthenticated", exception.Code);
    }

    [Fact]
    public async Task EmptyActorId_IsAProgrammingError()
    {
        // API boş sub'lı token'ı kimlik doğrulamada reddeder; buraya gelmesi bizim hatamızdır (500), 401 değil.
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _handler.HandleAsync(new GetMeQuery(Guid.Empty), CancellationToken.None));

        Assert.Null(_users.ReceivedUserId);
    }

    [Fact]
    public void Result_ToString_DoesNotRevealPersonalData()
    {
        var me = new MeResult(ActorId, "ahmet@example.com", "Ahmet", "Yılmaz", "+90 555 123 45 67", true, IsAdmin: false, null);

        var text = me.ToString();

        Assert.DoesNotContain("ahmet@example.com", text);
        Assert.DoesNotContain("Yılmaz", text);
        Assert.DoesNotContain("555", text);
        Assert.Contains(ActorId.ToString(), text);
    }
}
