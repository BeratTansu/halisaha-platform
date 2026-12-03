using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Halisaha.Infrastructure.Identity;
using Halisaha.Infrastructure.Tests.Fixtures;
using Halisaha.Infrastructure.Tests.TestData;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Halisaha.Infrastructure.Tests.Persistence;

/// <summary>
/// Dilim 13: maç detayının ve aramanın "isteyenin gerçekleri" kısmı gerçek PostgreSQL'de. Her kişi yalnızca kendi
/// durumunu görür; başkasının isteği, başka maçtaki isteği ve kapanmış istekler karışmaz; detay yine tek SQL komutu.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MatchViewerQueriesTests(PostgresFixture fixture) : IAsyncLifetime
{
    private readonly GraphBuilder _graph = new(fixture);
    private readonly CommandLog _commands = new();
    private ServiceProvider _services = null!;

    // Ahmet açar; Deniz kadroda; Mert başvurdu; Can davetli; Emre'nin başvurusu reddedildi; Bora daveti reddetti;
    // Ali yalnızca başka maça başvurdu; Zeynep'in oyuncu profili yok (admin gibi).
    private Guid _matchId, _otherMatchId, _ahmet, _deniz, _mert, _can, _emre, _bora, _ali, _zeynep;
    private Guid _mertsApplication, _cansInvitation;
    private int _districtId;

    public async Task InitializeAsync()
    {
        _services = InfrastructureServices.Build(fixture, services => services.AddLogging(b => b.AddProvider(_commands)));

        _districtId = await _graph.CreateDistrictAsync();
        (_ahmet, _deniz, _mert, _can, _emre, _bora, _ali) = (
            await PlayerAsync("Ahmet"), await PlayerAsync("Deniz"), await PlayerAsync("Mert"), await PlayerAsync("Can"),
            await PlayerAsync("Emre"), await PlayerAsync("Bora"), await PlayerAsync("Ali"));
        _zeynep = await UserWithoutProfileAsync();
        var venueId = await _graph.CreateVenueAsync(_districtId);
        _matchId = await _graph.CreateOpenMatchAsync(_ahmet, venueId);
        _otherMatchId = await _graph.CreateOpenMatchAsync(_ahmet, venueId);

        var denizsApplication = await SendAsync(_matchId, m => RequestPolicy.Apply(m, _deniz, [], TestClock.Now));
        await CloseAsync(_matchId, denizsApplication, (m, r) => RequestPolicy.Accept(m, r, _ahmet, TestClock.Now));
        _mertsApplication = await SendAsync(_matchId, m => RequestPolicy.Apply(m, _mert, [], TestClock.Now));
        _cansInvitation = await SendAsync(_matchId, m => RequestPolicy.Invite(m, _ahmet, _can, [], 0, TestClock.Now));
        var emresApplication = await SendAsync(_matchId, m => RequestPolicy.Apply(m, _emre, [], TestClock.Now));
        await CloseAsync(_matchId, emresApplication, (m, r) => RequestPolicy.Reject(m, r, _ahmet, TestClock.Now));
        var borasInvitation = await SendAsync(_matchId, m => RequestPolicy.Invite(m, _ahmet, _bora, [], 0, TestClock.Now));
        await CloseAsync(_matchId, borasInvitation, (m, r) => RequestPolicy.Reject(m, r, _bora, TestClock.Now));
        await SendAsync(_otherMatchId, m => RequestPolicy.Apply(m, _ali, [], TestClock.Now));
    }

    public Task DisposeAsync() => _services.DisposeAsync().AsTask();

    [Fact]
    public async Task Detail_EveryoneGetsOnlyTheirOwnFacts()
    {
        var expected = new (Guid Viewer, MatchViewerRow Row, bool HasProfile)[]
        {
            (_ahmet, new(IsOrganizer: true, IsParticipant: true, null, null, false), true),
            (_deniz, new(false, true, null, null, false), true),
            (_mert, new(false, false, _mertsApplication, RequestType.Application, false), true),
            (_can, new(false, false, _cansInvitation, RequestType.Invitation, false), true),
            (_emre, new(false, false, null, null, ApplicationRejected: true), true),
            (_bora, new(false, false, null, null, false), true), // reddettiği davet başvurusunu engellemez
            (_ali, new(false, false, null, null, false), true),  // başka maçtaki başvurusu buraya karışmaz
            (_zeynep, new(false, false, null, null, false), false),
        };

        foreach (var (viewer, row, hasProfile) in expected)
        {
            var snapshot = await DetailAsync(viewer);
            Assert.Equal((row, hasProfile), (snapshot.Viewer, snapshot.ViewerHasProfile));
        }
    }

    [Fact]
    public async Task Detail_WithTheViewer_IsStillOneSqlCommand()
    {
        _commands.Clear();

        await DetailAsync(_mert);

        Assert.Single(_commands.Commands);
    }

    [Fact]
    public async Task Search_InADistrict_CarriesTheSearchersFacts()
    {
        Assert.Equal(new MatchViewerRow(false, false, _mertsApplication, RequestType.Application, false),
            (await RowAsync(new InDistrict(_districtId), _mert)).Viewer);
        Assert.Equal(new MatchViewerRow(true, true, null, null, false), (await RowAsync(new InDistrict(_districtId), _ahmet)).Viewer);
    }

    [Fact]
    public async Task Search_NearAPoint_CarriesTheSearchersFacts() // konum aramasında projeksiyon ayrı yazılı: ayrıca sınanır
    {
        var near = new NearPoint(41.0, 29.0, RadiusKm: 1);

        Assert.Equal(new MatchViewerRow(false, false, _cansInvitation, RequestType.Invitation, false), (await RowAsync(near, _can)).Viewer);
        Assert.Equal(new MatchViewerRow(false, false, null, null, true), (await RowAsync(near, _emre)).Viewer);
        Assert.Equal(new MatchViewerRow(false, true, null, null, false), (await RowAsync(near, _deniz)).Viewer);
    }

    private async Task<MatchSnapshot> DetailAsync(Guid viewerId)
    {
        using var scope = _services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<IMatchQueries>().GetAsync(_matchId, viewerId, CancellationToken.None))!;
    }

    private async Task<MatchSearchRow> RowAsync(SearchArea area, Guid viewerId)
    {
        using var scope = _services.CreateScope();
        var rows = await scope.ServiceProvider.GetRequiredService<IMatchQueries>()
            .SearchAsync(new MatchSearchCriteria(area, TestClock.Now, 0, 200, viewerId), CancellationToken.None);
        return Assert.Single(rows, r => r.Id == _matchId);
    }

    private async Task<Guid> SendAsync(Guid matchId, Func<Match, MatchRequest> send)
    {
        var id = Guid.Empty;
        await InTransactionAsync(async (matches, requests, ct) =>
        {
            var request = send((await matches.GetForUpdateAsync(matchId, ct))!);
            requests.Add(request);
            id = request.Id;
        });
        return id;
    }

    private Task CloseAsync(Guid matchId, Guid requestId, Action<Match, MatchRequest> close) =>
        InTransactionAsync(async (matches, requests, ct) =>
            close((await matches.GetForUpdateAsync(matchId, ct))!, (await requests.GetAsync(requestId, matchId, ct))!));

    private async Task InTransactionAsync(Func<IMatchRepository, IMatchRequestRepository, CancellationToken, Task> work)
    {
        using var scope = _services.CreateScope();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IUnitOfWork>();
        await unitOfWork.ExecuteInTransactionAsync(ct => work(
            scope.ServiceProvider.GetRequiredService<IMatchRepository>(),
            scope.ServiceProvider.GetRequiredService<IMatchRequestRepository>(), ct), CancellationToken.None);
    }

    private async Task<Guid> PlayerAsync(string firstName)
    {
        var userId = await UserWithoutProfileAsync(firstName);
        await using var context = fixture.CreateContext();
        context.PlayerProfiles.Add(new PlayerProfile(userId, Position.Midfielder, 3, _districtId));
        await context.SaveChangesAsync();
        return userId;
    }

    private async Task<Guid> UserWithoutProfileAsync(string firstName = "Zeynep")
    {
        var userId = Guid.NewGuid();
        var email = $"{userId:N}@test.local";
        await using var context = fixture.CreateContext();
        context.Users.Add(new ApplicationUser
        {
            Id = userId,
            FirstName = firstName,
            LastName = "Test",
            Email = email,
            NormalizedEmail = email.ToUpperInvariant(),
            CreatedAt = TestClock.Now,
        });
        await context.SaveChangesAsync();
        return userId;
    }
}
