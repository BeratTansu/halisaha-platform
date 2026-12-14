using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Players;
using Halisaha.Application.Queries.Suggestions;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Tests.Queries.Suggestions;

/// <summary>Dilim 20: "Sana uygun maçlar" — eşik, sıralama, en fazla beş, iki gerekçe, kadronun gücü ve tanıdıklar.</summary>
public sealed class SuggestMatchesHandlerTests
{
    private const int Kadikoy = 34023;
    private const int Kartal = 34024;
    private const int Istanbul = 34;

    // 11 Aralık 2026, 12:00 Türkiye (09:00 UTC).
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private readonly FakeSuggestionQueries _suggestions = new();
    private readonly FakeTeammateQueries _teammates = new();
    private readonly FakePlayerStatsQueries _stats = new();
    private readonly Guid _ahmet = Guid.NewGuid();

    private readonly FakeFriendStore _friends = new(new CallLog());

    private readonly FakeAvailabilityRepository _availability = new();
    private readonly FakePoolQueries _pool = new();

    private SuggestMatchesHandler Handler => new(_suggestions, _availability, _pool, _teammates, _friends, _stats, new FixedTimeProvider(Now));

    private Task<IReadOnlyList<MatchSuggestionResult>> SuggestAsync() =>
        Handler.HandleAsync(new SuggestMatchesQuery(_ahmet), CancellationToken.None);

    private void AhmetIs(Position position = Position.Midfielder, int level = 3, int district = Kadikoy, params DateTimeOffset[] recent) =>
        _suggestions.Players.Add(new SuggestionPlayerRow(_ahmet, district, Istanbul, position, level, recent, []));

    // Dilim 27: karma 7'ye 7'nin varsayılan dizilişi (3-2-1) iki takım için dolu; yalnızca kaleci sorusu açık kalır.
    private static readonly List<Position> FullOutfield =
        [.. Enumerable.Repeat(Position.Defender, 6), .. Enumerable.Repeat(Position.Midfielder, 4), .. Enumerable.Repeat(Position.Forward, 2)];

    // Akşam 20:00 Türkiye = 17:00 UTC.
    private static DateTimeOffset Evening(int day) => new(2026, 12, day, 17, 0, 0, TimeSpan.Zero);

    private SuggestionMatchRow Candidate(
        int district = Kartal, DateTimeOffset? startsAt = null, int capacity = 14, bool hasGoalkeeper = true,
        params Guid[] roster)
    {
        var row = new SuggestionMatchRow(
            Guid.NewGuid(), MatchType.Mixed, startsAt ?? Evening(12), capacity, 0,
            roster.Length == 0 ? [Guid.NewGuid()] : roster, null, null,
            hasGoalkeeper ? FullOutfield.Append(Position.Goalkeeper).Append(Position.Goalkeeper).ToList() : FullOutfield,
            1, "Saha", district, "İlçe", Istanbul);
        _suggestions.Candidates.Add(row);
        return row;
    }

    [Fact]
    public async Task AvailabilityThatCoversTheMatch_PutsItFirst_WithTheAvailableReason()
    {
        // Dilim 27 (D9): Ahmet perşembe akşamı müsait; aynı ilçede iki eş maç, biri perşembe 20:00 (Türkiye), biri cumartesi.
        AhmetIs(district: Kadikoy);
        var turkey = Halisaha.Application.Commands.Availability.AvailabilityClock.Zone;
        _availability.Add(new Halisaha.Domain.Entities.PlayerAvailability(
            _ahmet,
            new Halisaha.Domain.Entities.AvailabilityChoice(
                [new DateOnly(2026, 12, 17)], AvailabilitySlots.Evening, PositionSet.Any, [Kadikoy], AvailabilityVisibility.Everyone, false),
            new DateOnly(2026, 12, 11), turkey, Now.AddDays(-1)));
        var saturday = Candidate(Kadikoy, Evening(12));
        var thursday = Candidate(Kadikoy, Evening(17));

        var suggestions = await SuggestAsync();

        Assert.Equal([thursday.Id, saturday.Id], suggestions.Select(s => s.Match.Id));
        Assert.Equal([FitReason.SameDistrict, FitReason.Available], suggestions[0].Reasons);
    }

    [Fact]
    public async Task BusyAtThatTime_GivesNoAvailableSignal()
    {
        // D10: Ahmet perşembe akşamı başka bir maçın kadrosunda (perşembe 19:00 Türkiye).
        AhmetIs(district: Kadikoy);
        _availability.Add(new Halisaha.Domain.Entities.PlayerAvailability(
            _ahmet,
            new Halisaha.Domain.Entities.AvailabilityChoice(
                [new DateOnly(2026, 12, 17)], AvailabilitySlots.Evening, PositionSet.Any, [Kadikoy], AvailabilityVisibility.Everyone, false),
            new DateOnly(2026, 12, 11), Halisaha.Application.Commands.Availability.AvailabilityClock.Zone, Now));
        _pool.Busy[_ahmet] = [new DateTimeOffset(2026, 12, 17, 16, 0, 0, TimeSpan.Zero)];
        Candidate(Kadikoy, Evening(17));

        Assert.DoesNotContain(FitReason.Available, Assert.Single(await SuggestAsync()).Reasons);
    }

    [Fact]
    public async Task AnExpiredAvailability_GivesNoSignal()
    {
        AhmetIs(district: Kadikoy);
        _availability.Add(new Halisaha.Domain.Entities.PlayerAvailability(
            _ahmet,
            new Halisaha.Domain.Entities.AvailabilityChoice(
                [new DateOnly(2026, 12, 10)], AvailabilitySlots.Any, PositionSet.Any, [Kadikoy], AvailabilityVisibility.Everyone, true),
            new DateOnly(2026, 12, 10), Halisaha.Application.Commands.Availability.AvailabilityClock.Zone, Now.AddDays(-29)));
        Candidate(Kadikoy, Evening(17));

        Assert.DoesNotContain(FitReason.Available, Assert.Single(await SuggestAsync()).Reasons);
    }

    [Fact]
    public async Task ASuggestedMatch_CarriesTheFriendsInIt()
    {
        // Dilim 26 (V5): şeritteki kartta da "Mert bu maçta".
        AhmetIs(district: Kadikoy);
        var match = Candidate(Kadikoy);
        _friends.InMatch[match.Id] = new Halisaha.Application.Queries.Matches.FriendsInMatchResult("Mert K.", 2);

        var suggestion = Assert.Single(await SuggestAsync());

        Assert.Equal(("Mert K.", 2), (suggestion.Match.Friends!.FirstName, suggestion.Match.Friends.Count));
    }

    [Fact]
    public async Task NoProfile_IsAnEmptyList_WithoutLookingForMatches()
    {
        Candidate(Kadikoy);

        Assert.Empty(await SuggestAsync());
        Assert.Null(_suggestions.ReceivedCandidates);
    }

    [Fact]
    public async Task Candidates_AreAskedInThePlayersProvince_AtTheCurrentTime()
    {
        AhmetIs();

        await SuggestAsync();

        Assert.Equal((_ahmet, Istanbul, Now, SuggestMatchesHandler.MaxCandidates), _suggestions.ReceivedCandidates);
    }

    [Fact]
    public async Task AMatchBelowTheThreshold_IsNotSuggested()
    {
        // Kartal'da (aynı il: 10) ve kadro seviyesi bilinmiyor: 10 < 30.
        AhmetIs();
        Candidate(Kartal);

        Assert.Empty(await SuggestAsync());
    }

    [Fact]
    public async Task TheKeeperlessMatch_ComesFirst_ForAhmetTheKeeper_WithItsReasons()
    {
        AhmetIs(Position.Goalkeeper);
        var mert = Guid.NewGuid();
        _stats.Snapshots[mert] = new PlayerStatsSnapshot(0, null, [], SkillLevel: 3);
        var withKeeper = Candidate(Kadikoy, Evening(12), hasGoalkeeper: true, roster: mert);
        var withoutKeeper = Candidate(Kadikoy, Evening(13), hasGoalkeeper: false, roster: mert);

        var suggestions = await SuggestAsync();

        Assert.Equal([withoutKeeper.Id, withKeeper.Id], suggestions.Select(s => s.Match.Id));
        // 30 ilçe, 20 kaleci, 20 seviye: ilk ikisi gösterilir.
        Assert.Equal([FitReason.SameDistrict, FitReason.GoalkeeperNeeded], suggestions[0].Reasons);
        Assert.Equal([FitReason.SameDistrict, FitReason.SimilarLevel], suggestions[1].Reasons);
    }

    [Fact]
    public async Task EqualScores_GoEarliestFirst()
    {
        AhmetIs();
        var later = Candidate(Kadikoy, Evening(14));
        var earlier = Candidate(Kadikoy, Evening(12));

        Assert.Equal([earlier.Id, later.Id], (await SuggestAsync()).Select(s => s.Match.Id));
    }

    [Fact]
    public async Task AtMostFive_AreSuggested()
    {
        AhmetIs();
        for (var day = 12; day < 19; day++)
        {
            Candidate(Kadikoy, Evening(day));
        }

        Assert.Equal(MatchFit.MaxSuggestions, (await SuggestAsync()).Count);
    }

    [Fact]
    public async Task TheRosterStrength_UsesRatingsAndSkipsUnknownMembers()
    {
        // Ahmet seviye 3. Mert seviye 5 ama üç kez 1 almış: güç (3·1 + 3·5)/6 = 3. Silinmiş üyenin seviyesi yok, sayılmaz.
        AhmetIs();
        var mert = Guid.NewGuid();
        var deleted = Guid.NewGuid();
        _stats.Snapshots[mert] = new PlayerStatsSnapshot(3, 1.0, [], SkillLevel: 5);
        var match = Candidate(Kartal, roster: [mert, deleted]);

        var suggestion = Assert.Single(await SuggestAsync());

        Assert.Equal(match.Id, suggestion.Match.Id);
        Assert.Equal([FitReason.SimilarLevel, FitReason.SameProvince], suggestion.Reasons);
        Assert.Contains(_ahmet, _stats.ReceivedIds!);
    }

    [Fact]
    public async Task Teammates_OnTheRoster_CountAsKnown()
    {
        AhmetIs();
        var mert = Guid.NewGuid();
        _teammates.Teammates.Add(new TeammateResult(mert, "Mert K.", Position.Forward, 3, Now.AddDays(-7)));
        Candidate(Kadikoy, roster: [Guid.NewGuid(), mert]);

        var suggestion = Assert.Single(await SuggestAsync());

        Assert.Equal([FitReason.SameDistrict, FitReason.KnowsSomeone], suggestion.Reasons);
        Assert.Equal((_ahmet, ListTeammatesHandler.MaxTeammates), _teammates.Received);
    }

    [Fact]
    public async Task TheUsualTime_IsReadInTurkishTime()
    {
        // Üç gece maçı (23:00 Türkiye = 20:00 UTC); aday da 23:00 Türkiye. UTC saatiyle bakılsa "akşam" sanılırdı.
        AhmetIs(recent: [Night(1), Night(3), Night(5)]);
        Candidate(Kadikoy, Night(13));

        var suggestion = Assert.Single(await SuggestAsync());

        Assert.Equal([FitReason.SameDistrict, FitReason.UsualTime], suggestion.Reasons);

        static DateTimeOffset Night(int day) => new(2026, 12, day, 20, 0, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task ANightPlayer_IsNotToldAnEveningMatchIsHisUsualTime()
    {
        // Üç maçı 21:30 Türkiye (gece) = 18:30 UTC. Aday 20:30 Türkiye (akşam) = 17:30 UTC. UTC saatiyle ikisi de "akşam"
        // görünür ve yanlış "Genelde bu saatte" çıkardı.
        AhmetIs(recent: [Late(1), Late(3), Late(5)]);
        Candidate(Kadikoy, new DateTimeOffset(2026, 12, 13, 17, 30, 0, TimeSpan.Zero));

        var suggestion = Assert.Single(await SuggestAsync());

        Assert.Equal([FitReason.SameDistrict], suggestion.Reasons);

        static DateTimeOffset Late(int day) => new(2026, 12, day, 18, 30, 0, TimeSpan.Zero);
    }

    [Fact]
    public async Task TheSummary_CarriesTheMissingCount_AndNoRelationBadge()
    {
        AhmetIs();
        Candidate(Kadikoy, capacity: 4, roster: [Guid.NewGuid(), Guid.NewGuid()]);

        var match = Assert.Single(await SuggestAsync()).Match;

        Assert.Equal(2, match.MissingPlayers);
        Assert.Null(match.MyStatus);
        Assert.Null(match.DistanceKm);
    }
}
