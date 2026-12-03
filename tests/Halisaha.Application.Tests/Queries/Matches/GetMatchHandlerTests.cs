using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Queries.Venues;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Matches;

/// <summary>
/// Detayın hesaplanan kısmı: eksik oyuncu ve görünen durum, saklanan gerçeklerden ve TimeProvider'ın "şu an"ından.
/// Durum tablosunun tamamı domain testlerinde (MatchStateTests); burada handler'ın doğru girdileri verdiği sınanır.
/// </summary>
public class GetMatchHandlerTests
{
    private static readonly DateTimeOffset StartsAt = new(2026, 12, 5, 17, 0, 0, TimeSpan.Zero);
    private static readonly Guid MatchId = Guid.Parse("0d6f2c1a-7b3e-4c5d-9e8f-1a2b3c4d5e6f");

    private readonly FakeMatchQueries _matches = new();

    [Fact]
    public async Task UnknownMatch_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() => HandleAsync(at: StartsAt.AddDays(-1)));

        Assert.Equal("match.not_found", exception.Code);
        Assert.Equal(DomainErrorKind.NotFound, exception.Kind);
    }

    [Fact]
    public async Task OpenMatch_WithFreeSpots_IsOpen_AndCountsMissingPlayers()
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3);

        var result = await HandleAsync(at: StartsAt.AddHours(-1));

        Assert.Equal(MatchId, _matches.ReceivedMatchId);
        Assert.Equal(9, result.MissingPlayers); // 14 - (2 dışarıdan + 3 kadroda)
        Assert.Equal(MatchState.Open, result.State);
        Assert.Equal("Ahmet Y.", result.OrganizerDisplayName);
        Assert.Equal(StartsAt, result.StartsAt);
    }

    [Fact]
    public async Task NoFreeSpot_BeforeKickOff_IsFull()
    {
        _matches.Single = Snapshot(capacity: 10, external: 4, roster: 6);

        var result = await HandleAsync(at: StartsAt.AddHours(-1));

        Assert.Equal((0, MatchState.Full), (result.MissingPlayers, result.State));
    }

    [Fact]
    public async Task TheSameMatch_ReadAfterKickOff_IsStarted() // durum saklanmıyor: saat ilerleyince kendiliğinden değişir
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3);

        Assert.Equal(MatchState.Started, (await HandleAsync(at: StartsAt)).State);
    }

    [Fact]
    public async Task CancelledMatch_IsStillReturned_AsCancelled()
    {
        _matches.Single = Snapshot(capacity: 14, external: 2, roster: 3) with { Status = MatchStatus.Cancelled };

        Assert.Equal(MatchState.Cancelled, (await HandleAsync(at: StartsAt.AddHours(-1))).State);
    }

    [Fact]
    public async Task Roster_OfAnUnknownMatch_Is404()
    {
        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new GetRosterHandler(_matches).HandleAsync(new GetRosterQuery(MatchId), CancellationToken.None));

        Assert.Equal(("match.not_found", DomainErrorKind.NotFound), (exception.Code, exception.Kind));
    }

    private Task<MatchDetailResult> HandleAsync(DateTimeOffset at) =>
        new GetMatchHandler(_matches, new FixedTimeProvider(at)).HandleAsync(new GetMatchQuery(MatchId), CancellationToken.None);

    private static MatchSnapshot Snapshot(int capacity, int external, int roster) => new(
        MatchId, MatchType.Mixed, MatchStatus.Open, StartsAt, capacity, external, roster, "Kramponsuz gelmeyin.", "Ahmet Y.",
        new VenueResult(7, "Arena", "Moda Cd. 1", 40.98, 29.03, true, new LocationSummary(1, "Kadıköy"), new LocationSummary(34, "İstanbul")));
}
