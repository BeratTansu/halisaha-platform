using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Matches;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Matches;

/// <summary>
/// Dilim 18: dengeleme önizlemesi. Handler'ın işi doğru girdileri vermek: üyenin gücü (seviye + puan), +1'in gücü (verilen
/// seviye ya da üye ortalaması), sabit +1, şu anki takım; yazmamak; kuralı maça sormak.
/// </summary>
public sealed class PreviewTeamBalanceHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 9, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.Parse("d0000000-0000-4000-8000-000000000001");
    private static readonly Guid Mert = Guid.Parse("d0000000-0000-4000-8000-000000000002");
    private static readonly Guid Emre = Guid.Parse("d0000000-0000-4000-8000-000000000003");
    private static readonly Guid Deniz = Guid.Parse("d0000000-0000-4000-8000-000000000004");

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeMatchQueries _queries = new();
    private readonly FakePlayerStatsQueries _stats = new();

    public PreviewTeamBalanceHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork);
    }

    [Fact]
    public async Task Ratings_CanOutweighTheSelfReportedLevel()
    {
        // Herkes seviye 3 yazmış; Ahmet ile Mert'in 30 puanı 5 ortalamalı: gerçekte güçlüler, ayrılmalılar.
        var match = Arrange(guests: []);
        Stats(Ahmet, level: 3, average: 5, count: 30);
        Stats(Mert, level: 3, average: 5, count: 30);
        Stats(Emre, level: 3, average: null, count: 0);
        Stats(Deniz, level: 3, average: null, count: 0);

        var preview = await Handler().HandleAsync(new PreviewTeamBalanceQuery(Ahmet, match.Id), CancellationToken.None);

        var teams = TeamsOf(preview);
        Assert.NotEqual(teams[Ahmet], teams[Mert]);
        Assert.Equal(new[] { Ahmet, Mert, Emre, Deniz }.Order(), _stats.ReceivedIds!.Order());
        Assert.Equal(["matches.read (OUTSIDE transaction)"], _log.Calls); // okuma; transaction yok, yazma yok
    }

    [Fact]
    public async Task AGuestWithALevel_IsPlacedByTheAlgorithm_WithThatLevel()
    {
        // 2'ye 2: Ahmet 5, Mert 1, Emre 1 ve seviyesi 5 verilen +1. Doğru bölünme: Ahmet + biri 1, +1 + diğer 1.
        var match = Arrange(guests: [new GuestEntry(null, null, null)], members: [Ahmet, Mert, Emre], capacity: 4);
        Stats(Ahmet, 5);
        Stats(Mert, 1);
        Stats(Emre, 1);
        var guestId = match.Guests.Single().Id;

        var preview = await Handler().HandleAsync(
            new PreviewTeamBalanceQuery(Ahmet, match.Id, [new GuestLevelEntry(guestId, 5)]), CancellationToken.None);

        var teams = TeamsOf(preview);
        Assert.NotEqual(teams[Ahmet], GuestTeam(preview, 0));
        Assert.Equal(0, preview.DifferencePercent);
    }

    [Theory]
    [InlineData(Team.A)]
    [InlineData(Team.B)]
    public async Task APlacedGuestWithoutALevel_StaysOnItsTeam(Team placed)
    {
        var match = Arrange(guests: [new GuestEntry(null, null, null)], members: [Ahmet, Mert, Emre], capacity: 4);
        Stats(Ahmet, 5);
        Stats(Mert, 1);
        Stats(Emre, 1);
        var guest = match.Guests.Single();
        _queries.Roster = _queries.Roster! with { Guests = [new RosterGuestResult(guest.Id, null, null, placed, Position.Defender, 0)] };

        var preview = await Handler().HandleAsync(new PreviewTeamBalanceQuery(Ahmet, match.Id), CancellationToken.None);

        Assert.Equal(placed, GuestTeam(preview, 0));
    }

    [Fact]
    public async Task PlacedGuestsWithoutALevel_StayEvenWhenTheRuleWouldSplitThem()
    {
        // İki kaleci +1, organizatör ikisini de A'ya koymuş: kural normalde kalecileri ayırırdı; seviye verilmedikçe dokunmaz.
        var match = Arrange(guests: [new GuestEntry(null, null, Position.Goalkeeper), new GuestEntry(null, null, Position.Goalkeeper)], members: [Ahmet, Mert], capacity: 4);
        Stats(Ahmet, 3);
        Stats(Mert, 3);
        _queries.Roster = _queries.Roster! with
        {
            Guests = [.. match.Guests.OrderBy(g => g.Ordinal).Select((g, i) => new RosterGuestResult(g.Id, null, Position.Goalkeeper, Team.A, i == 0 ? Position.Goalkeeper : Position.Defender, 0))],
        };

        var preview = await Handler().HandleAsync(new PreviewTeamBalanceQuery(Ahmet, match.Id), CancellationToken.None);

        Assert.Equal((Team.A, Team.A), (GuestTeam(preview, 0), GuestTeam(preview, 1)));
        Assert.Equal((2, 0), (preview.GoalkeepersA, preview.GoalkeepersB));
    }

    [Fact]
    public async Task AnUnplacedGuestWithoutALevel_CountsAsTheMemberAverage()
    {
        // Üyeler 5, 5, 2 → ortalama 4. +1 (4) ile 2'lik oyuncu bir takımda (6), iki 5'lik ayrı düşemez: 5 + 2 / 5 + 4 en iyisi.
        var match = Arrange(guests: [new GuestEntry(null, null, null)], members: [Ahmet, Mert, Emre], capacity: 4);
        Stats(Ahmet, 5);
        Stats(Mert, 5);
        Stats(Emre, 2);

        var preview = await Handler().HandleAsync(new PreviewTeamBalanceQuery(Ahmet, match.Id), CancellationToken.None);

        Assert.Equal(22, preview.DifferencePercent); // (9 − 7) / 9 = %22: +1 ortalamaydı (4), 3 ya da 5 değil
    }

    [Fact]
    public async Task Moved_IsCountedAgainstTheCurrentPitch()
    {
        var match = Arrange(guests: []);
        Stats(Ahmet, 5);
        Stats(Mert, 5);
        Stats(Emre, 1);
        Stats(Deniz, 1);
        // Şu an Ahmet ve Mert A'da, Emre ve Deniz B'de (organizatörün düzeni).
        _queries.Roster = _queries.Roster! with
        {
            Players =
            [
                Player(Ahmet, Team.A), Player(Mert, Team.A), Player(Emre, Team.B), Player(Deniz, Team.B),
            ],
        };

        var preview = await Handler().HandleAsync(new PreviewTeamBalanceQuery(Ahmet, match.Id), CancellationToken.None);

        Assert.Equal(2, preview.Moved);
    }

    [Fact]
    public async Task ALevelForAGuestNotInTheMatch_Is409RosterChanged()
    {
        var match = Arrange(guests: []);

        var error = await Assert.ThrowsAsync<DomainException>(() => Handler().HandleAsync(
            new PreviewTeamBalanceQuery(Ahmet, match.Id, [new GuestLevelEntry(Guid.NewGuid(), 3)]), CancellationToken.None));

        Assert.Equal(("lineup.roster_changed", DomainErrorKind.Conflict), (error.Code, error.Kind));
    }

    [Fact]
    public async Task TheMatchRule_RunsBeforeTheRosterIsRead()
    {
        var match = Arrange(guests: []);

        var error = await Assert.ThrowsAsync<DomainException>(() =>
            Handler().HandleAsync(new PreviewTeamBalanceQuery(Mert, match.Id), CancellationToken.None));

        Assert.Equal("match.not_organizer", error.Code);
        Assert.Equal(0, _stats.Calls);
    }

    [Fact]
    public async Task UnknownMatch_Is404()
    {
        var error = await Assert.ThrowsAsync<DomainException>(() =>
            Handler().HandleAsync(new PreviewTeamBalanceQuery(Ahmet, Guid.NewGuid()), CancellationToken.None));

        Assert.Equal("match.not_found", error.Code);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(null)]
    public async Task ALevelOutOfRange_Is400(int? level)
    {
        var match = Arrange(guests: []);

        await Assert.ThrowsAsync<ValidationException>(() => Handler().HandleAsync(
            new PreviewTeamBalanceQuery(Ahmet, match.Id, [new GuestLevelEntry(Guid.NewGuid(), level)]), CancellationToken.None));
    }

    private Match Arrange(IReadOnlyList<GuestEntry> guests, Guid[]? members = null, int capacity = 14)
    {
        members ??= [Ahmet, Mert, Emre, Deniz];
        var match = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(2), capacity, guests, null, Now.AddDays(-1));
        foreach (var member in members.Where(m => m != Ahmet))
        {
            var request = RequestPolicy.Apply(match, member, [], Now.AddHours(-2));
            RequestPolicy.Accept(match, request, Ahmet, Now.AddHours(-1));
        }

        _matches.Stored = match;
        _queries.Roster = new MatchRosterResult(
            [.. members.Select(m => Player(m, null))], guests.Count, MatchType.Mixed, capacity,
            Guests: [.. match.Guests.OrderBy(g => g.Ordinal).Select(g => new RosterGuestResult(g.Id, g.DisplayName, g.Position))]);
        return match;
    }

    private static RosterPlayerResult Player(Guid id, Team? team) =>
        new($"Oyuncu {Order(id)}", Position.Forward, id == Ahmet, id == Ahmet, null, team, team is null ? null : Position.Forward, team is null ? null : (int)(Order(id) % 2), id);

    private static int Order(Guid id) => id == Ahmet ? 0 : id == Mert ? 1 : id == Emre ? 2 : 3;

    private void Stats(Guid id, int level, double? average = null, int count = 0) =>
        _stats.Snapshots[id] = new PlayerStatsSnapshot(count, average, [], level);

    private static Dictionary<Guid, Team> TeamsOf(TeamBalancePreview preview) =>
        preview.Roster.Lineup!.Teams
            .SelectMany(t => t.Slots.Where(s => s.PlayerIndex is not null).Select(s => (preview.Roster.Players[s.PlayerIndex!.Value].PlayerId!.Value, t.Team)))
            .ToDictionary(x => x.Item1, x => x.Team);

    private static Team GuestTeam(TeamBalancePreview preview, int guestIndex) =>
        preview.Roster.Lineup!.Teams.Single(t => t.Slots.Any(s => s.GuestIndex == guestIndex)).Team;

    private PreviewTeamBalanceHandler Handler() =>
        new(new PreviewTeamBalanceQueryValidator(), _matches, _queries, _stats, new FixedTimeProvider(Now));
}
