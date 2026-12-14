using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Players;
using Halisaha.Application.Queries.Suggestions;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Suggestions;

/// <summary>Dilim 20: organizatöre davet önerisi — havuz birlikte oynadıklar, sıra uygunluk, etikette yalnızca görünür olan.</summary>
public sealed class SuggestInvitationsHandlerTests
{
    private const int Kadikoy = 34023;
    private const int Kartal = 34024;
    private const int Istanbul = 34;

    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ahmet = Guid.NewGuid();

    private readonly CallLog _log = new();
    private readonly FakeUnitOfWork _unitOfWork;
    private readonly FakeMatchRepository _matches;
    private readonly FakeSuggestionQueries _suggestions = new();
    private readonly FakeTeammateQueries _teammates = new();
    private readonly FakePlayerStatsQueries _stats = new();
    private readonly Match _match;

    public SuggestInvitationsHandlerTests()
    {
        _unitOfWork = new FakeUnitOfWork(_log);
        _matches = new FakeMatchRepository(_log, _unitOfWork);
        _match = Match.Create(Ahmet, 7, MatchType.Mixed, Now.AddDays(1), 14, 0, null, Now.AddDays(-1));
        _matches.Stored = _match;
        _suggestions.Matches[_match.Id] = new SuggestionMatchRow(
            _match.Id, MatchType.Mixed, _match.StartsAt, 14, 0, [Ahmet], null, null,
            // Dilim 27: dış hatlar dolu (iki takım 3-2-1), iki kale boş: yalnızca kaleci sorusu açık.
            [.. Enumerable.Repeat(Position.Defender, 6), .. Enumerable.Repeat(Position.Midfielder, 4), .. Enumerable.Repeat(Position.Forward, 2)],
            1, "Saha", Kadikoy, "Kadıköy", Istanbul);
        _stats.Snapshots[Ahmet] = new PlayerStatsSnapshot(0, null, [], SkillLevel: 3);
    }

    private SuggestInvitationsHandler Handler => new(_matches, _suggestions, _teammates, _friends, _stats, new FixedTimeProvider(Now));

    // Dilim 26: arkadaş havuzu (varsayılan boş).
    private readonly FakeFriendStore _friends = new(new CallLog());

    private Task<IReadOnlyList<InviteSuggestionResult>> SuggestAsync(Guid? actor = null, Guid? matchId = null) =>
        Handler.HandleAsync(new SuggestInvitationsQuery(actor ?? Ahmet, matchId ?? _match.Id), CancellationToken.None);

    private Guid Mate(string name, Position position, int together = 1, int district = Kartal, int level = 3, int daysAgo = 7)
    {
        var id = Guid.NewGuid();
        _teammates.Teammates.Add(new TeammateResult(id, name, position, together, Now.AddDays(-daysAgo)));
        _suggestions.Players.Add(new SuggestionPlayerRow(id, district, Istanbul, position, level, [], []));
        return id;
    }

    [Fact]
    public async Task AnUnknownMatch_Is404()
    {
        var error = await Assert.ThrowsAsync<DomainException>(() => SuggestAsync(matchId: Guid.NewGuid()));
        Assert.Equal("match.not_found", error.Code);
    }

    [Fact]
    public async Task SomeoneElse_Is403_BeforeAnyListIsRead()
    {
        Mate("Mert K.", Position.Forward);

        var error = await Assert.ThrowsAsync<DomainException>(() => SuggestAsync(actor: Guid.NewGuid()));

        Assert.Equal("match.not_organizer", error.Code);
        Assert.Null(_teammates.Received);
    }

    [Fact]
    public async Task AStartedMatch_Is409()
    {
        var late = new SuggestInvitationsHandler(_matches, _suggestions, _teammates, _friends, _stats, new FixedTimeProvider(_match.StartsAt));

        var error = await Assert.ThrowsAsync<DomainException>(
            () => late.HandleAsync(new SuggestInvitationsQuery(Ahmet, _match.Id), CancellationToken.None));

        Assert.Equal("match.started", error.Code);
    }

    [Fact]
    public async Task TheKeeper_ComesFirst_AndOnlyTheKeeperReasonIsShown()
    {
        // Kadroda kaleci yok, kadronun gücü 3. Mert: Kadıköy'de, seviye 5, Ahmet'le 5 maç → 30 ilçe + 10 seviye + 10 tanıdık = 50.
        // Emre: Kartal'da kaleci, seviye 3, 1 maç → 10 il + 20 seviye + 20 kaleci + 10 tanıdık = 60. Çok oynamak puanı geçemez.
        var mert = Mate("Mert K.", Position.Forward, together: 5, district: Kadikoy, level: 5);
        var emre = Mate("Emre D.", Position.Goalkeeper, together: 1, district: Kartal, level: 3);

        var suggestions = await SuggestAsync();

        Assert.Equal([emre, mert], suggestions.Select(s => s.Teammate.PlayerId));
        Assert.Equal([FitReason.GoalkeeperNeeded], suggestions[0].Reasons);
        // Mert'in puanında ilçe ve tanıdık var; organizatöre ikisi de gösterilmez.
        Assert.Empty(suggestions[1].Reasons);
    }

    [Fact]
    public async Task TheLine_ComesFromWhereHePlayedLately_NotFromHisProfile()
    {
        // Dilim 27 (D9): Can'ın profili forvet ama son maçlarında kalede durdu: kaleci açığı onu öne çıkarır.
        var can = Mate("Can", Position.Forward);
        _suggestions.Players[^1] = _suggestions.Players[^1] with { RecentLines = [Position.Goalkeeper, Position.Goalkeeper, Position.Forward] };
        var mert = Mate("Mert", Position.Forward);

        var suggestions = await SuggestAsync();

        Assert.Equal([can, mert], suggestions.Select(s => s.Teammate.PlayerId));
        Assert.Equal([FitReason.GoalkeeperNeeded], suggestions[0].Reasons);
    }

    [Fact]
    public async Task EqualScores_GoToWhoPlayedMoreWithYou_ThenMoreRecently()
    {
        var once = Mate("Can D.", Position.Forward, together: 1, daysAgo: 1);
        var oftenOld = Mate("Mert K.", Position.Forward, together: 4, daysAgo: 30);
        var oftenRecent = Mate("Emre D.", Position.Forward, together: 4, daysAgo: 2);

        Assert.Equal([oftenRecent, oftenOld, once], (await SuggestAsync()).Select(s => s.Teammate.PlayerId));
    }

    [Fact]
    public async Task ThoseOnTheRoster_OrWhoCannotBeInvitedNow_AreLeftOut()
    {
        var onRoster = Mate("Mert K.", Position.Forward);
        var pending = Mate("Emre D.", Position.Forward);
        var free = Mate("Can D.", Position.Forward);
        _suggestions.Matches[_match.Id] = _suggestions.Matches[_match.Id] with { RosterIds = [Ahmet, onRoster] };
        _suggestions.Uninvitable.Add(pending);

        var suggestion = Assert.Single(await SuggestAsync());

        Assert.Equal(free, suggestion.Teammate.PlayerId);
    }

    [Fact]
    public async Task NoTeammates_IsAnEmptyList()
    {
        Assert.Empty(await SuggestAsync());
        Assert.Equal((Ahmet, ListTeammatesHandler.MaxTeammates), _teammates.Received);
    }

    [Fact]
    public async Task ATeammateWithoutAProfileRow_StaysAtTheBottom_WithoutReasons()
    {
        var keeper = Mate("Emre D.", Position.Goalkeeper);
        var ghost = Guid.NewGuid();
        _teammates.Teammates.Add(new TeammateResult(ghost, "Can D.", Position.Goalkeeper, 9, Now));

        var suggestions = await SuggestAsync();

        Assert.Equal([keeper, ghost], suggestions.Select(s => s.Teammate.PlayerId));
        Assert.Empty(suggestions[1].Reasons);
    }
}
