using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Bekleyen isteklerim gerçek PostgreSQL'de (Dilim 10), iki yönde: bana gelen davetler ve gönderdiğim başvurular.
/// Yalnızca istenen tür ve bekleyenler; başlamış maçınki düşer, iptal edilmişinki kalır; en erken maç üstte; tek SQL.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MyPendingRequestsQueriesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;
    private int _districtId;
    private int _venueId;

    public async Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));
        _districtId = await _graph.CreateDistrictAsync();
        _venueId = await _graph.CreateVenueAsync(_districtId);
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task OnlyMyPendingInvitations_ToMatchesNotStarted_EarliestFirst_InOneCommand()
    {
        var (ahmet, mert, emre) = (await _graph.CreatePlayerAsync(_districtId), await _graph.CreatePlayerAsync(_districtId), await _graph.CreatePlayerAsync(_districtId));
        var now = TestClock.Now;

        var later = await OpenMatchAsync(ahmet, now.AddDays(3));
        var sooner = await OpenMatchAsync(ahmet, now.AddDays(1));
        var cancelled = await OpenMatchAsync(ahmet, now.AddDays(2));
        var started = await OpenMatchAsync(ahmet, now.AddHours(2));
        var withdrawn = await OpenMatchAsync(ahmet, now.AddDays(4));
        var applied = await OpenMatchAsync(ahmet, now.AddDays(5));

        // Davet sırası maç sırasının tersi: "en eski davet üstte" sıralaması burada kesin olarak ayrışır.
        var toLater = await SendAsync(later, m => RequestPolicy.Invite(m, ahmet, mert, [], 0, now));
        var toSooner = await SendAsync(sooner, m => RequestPolicy.Invite(m, ahmet, mert, [], 0, now.AddMinutes(2)));
        var toCancelled = await SendAsync(cancelled, m => RequestPolicy.Invite(m, ahmet, mert, [], 0, now.AddMinutes(1)));
        await ChangeAsync(cancelled, m => m.Cancel(ahmet, now));
        await SendAsync(started, m => RequestPolicy.Invite(m, ahmet, mert, [], 0, now));
        var toWithdrawn = await SendAsync(withdrawn, m => RequestPolicy.Invite(m, ahmet, mert, [], 0, now));
        await CloseAsync(withdrawn, toWithdrawn, (m, r) => RequestPolicy.Withdraw(m, r, ahmet, now));
        await SendAsync(applied, m => RequestPolicy.Apply(m, mert, [], now)); // başvuru: gelen davet değil
        await SendAsync(later, m => RequestPolicy.Invite(m, ahmet, emre, [], 0, now)); // başkasına
        _commands.Clear();

        using var scope = _services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IMatchRequestQueries>()
            .ListMyPendingAsync(mert, RequestType.Invitation, now.AddHours(3), CancellationToken.None); // "started" maç 1 saat önce başladı

        Assert.Single(_commands.Commands);
        Assert.Equal(
            [(toSooner, MatchStatus.Open), (toCancelled, MatchStatus.Cancelled), (toLater, MatchStatus.Open)],
            rows.Select(r => (r.RequestId, r.Status)));
        Assert.All(rows, r => Assert.Matches(@"^\S+ \S\.$", r.OrganizerDisplayName));
        Assert.All(rows, r => Assert.Equal(1, r.RosterCount)); // yalnızca organizatör
    }

    [Fact]
    public async Task OnlyMyPendingApplications_ToMatchesNotStarted_EarliestFirst_InOneCommand()
    {
        var (ahmet, mert, emre) = (await _graph.CreatePlayerAsync(_districtId), await _graph.CreatePlayerAsync(_districtId), await _graph.CreatePlayerAsync(_districtId));
        var now = TestClock.Now;

        var later = await OpenMatchAsync(ahmet, now.AddDays(3));
        var sooner = await OpenMatchAsync(ahmet, now.AddDays(1));
        var cancelled = await OpenMatchAsync(ahmet, now.AddDays(2));
        var started = await OpenMatchAsync(ahmet, now.AddHours(2));
        var withdrawn = await OpenMatchAsync(ahmet, now.AddDays(4));
        var accepted = await OpenMatchAsync(ahmet, now.AddDays(5));
        var invited = await OpenMatchAsync(ahmet, now.AddDays(6));

        // Başvuru sırası maç sırasının tersi: "en eski başvuru üstte" sıralaması burada kesin olarak ayrışır.
        var toLater = await SendAsync(later, m => RequestPolicy.Apply(m, mert, [], now));
        var toSooner = await SendAsync(sooner, m => RequestPolicy.Apply(m, mert, [], now.AddMinutes(2)));
        var toCancelled = await SendAsync(cancelled, m => RequestPolicy.Apply(m, mert, [], now.AddMinutes(1)));
        await ChangeAsync(cancelled, m => m.Cancel(ahmet, now));
        await SendAsync(started, m => RequestPolicy.Apply(m, mert, [], now));
        var toWithdrawn = await SendAsync(withdrawn, m => RequestPolicy.Apply(m, mert, [], now));
        await CloseAsync(withdrawn, toWithdrawn, (m, r) => RequestPolicy.Withdraw(m, r, mert, now));
        var toAccepted = await SendAsync(accepted, m => RequestPolicy.Apply(m, mert, [], now));
        await CloseAsync(accepted, toAccepted, (m, r) => RequestPolicy.Accept(m, r, ahmet, now));
        await SendAsync(invited, m => RequestPolicy.Invite(m, ahmet, mert, [], 0, now)); // davet: başvurum değil
        await SendAsync(later, m => RequestPolicy.Apply(m, emre, [], now)); // başkasının
        _commands.Clear();

        using var scope = _services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IMatchRequestQueries>()
            .ListMyPendingAsync(mert, RequestType.Application, now.AddHours(3), CancellationToken.None);

        Assert.Single(_commands.Commands);
        Assert.Equal(
            [(toSooner, MatchStatus.Open), (toCancelled, MatchStatus.Cancelled), (toLater, MatchStatus.Open)],
            rows.Select(r => (r.RequestId, r.Status)));
        Assert.Equal([now.AddMinutes(2), now.AddMinutes(1), now], rows.Select(r => r.SentAt));
        Assert.All(rows, r => Assert.Matches(@"^\S+ \S\.$", r.OrganizerDisplayName));
    }

    private async Task<Guid> OpenMatchAsync(Guid organizerId, DateTimeOffset startsAt)
    {
        var match = Match.Create(organizerId, _venueId, MatchType.Mixed, startsAt, 14, 0, null, TestClock.Now.AddDays(-1));
        await using var context = fixture.CreateContext();
        context.Matches.Add(match);
        await context.SaveChangesAsync();
        return match.Id;
    }

    private async Task<Guid> SendAsync(Guid matchId, Func<Match, MatchRequest> send)
    {
        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        var request = send(match);
        context.MatchRequests.Add(request);
        await context.SaveChangesAsync();
        return request.Id;
    }

    private async Task ChangeAsync(Guid matchId, Action<Match> change)
    {
        await using var context = fixture.CreateContext();
        change(await GraphBuilder.LoadMatchWithRosterAsync(context, matchId));
        await context.SaveChangesAsync();
    }

    private async Task CloseAsync(Guid matchId, Guid requestId, Action<Match, MatchRequest> close)
    {
        await using var context = fixture.CreateContext();
        var match = await GraphBuilder.LoadMatchWithRosterAsync(context, matchId);
        close(match, context.MatchRequests.Single(r => r.Id == requestId));
        await context.SaveChangesAsync();
    }
}
