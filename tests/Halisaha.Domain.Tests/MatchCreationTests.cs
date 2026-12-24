using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

public class MatchCreationTests
{
    // Happy path: an open match whose only participant is the organizer, with no team and no attendance yet.
    [Fact]
    public void Create_WithValidData_OpensMatchWithOrganizerAsFirstParticipant()
    {
        var match = TestData.OpenMatch();

        Assert.Equal(MatchStatus.Open, match.Status);
        Assert.Equal(TestData.Now, match.CreatedAt);
        Assert.Single(match.Participations);

        var organizer = match.ParticipationOf(TestData.Organizer);
        Assert.NotNull(organizer);
        Assert.Equal(match.Id, organizer.MatchId);
        Assert.Null(organizer.Team);
        Assert.Equal(Attendance.NotRecorded, organizer.Attendance);
    }

    // 14 capacity - 2 external - 1 organizer = 11 missing.
    [Fact]
    public void Create_WithExternalPlayers_ComputesMissingPlayers()
    {
        var match = TestData.OpenMatch(capacity: 14, externalPlayerCount: 2);

        Assert.Equal(11, match.MissingPlayers);
        Assert.False(match.IsFull);
    }

    // Start time equal to now counts as "in the past" too.
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Create_WithStartNotInFuture_Throws(int minutesFromNow)
    {
        var startsAt = TestData.Now.AddMinutes(minutesFromNow);

        var ex = Assert.Throws<DomainException>(() =>
            Match.Create(TestData.Organizer, 1, MatchType.Mixed, startsAt, 14, 0, null, TestData.Now));
        Assert.Equal("match.start_in_past", ex.Code);
    }

    // Dilim 7: a match can be scheduled at most 30 days ahead; exactly 30 days is still allowed.
    [Fact]
    public void Create_ExactlyAtTheScheduleLimit_Succeeds()
    {
        var match = Match.Create(TestData.Organizer, 1, MatchType.Mixed, TestData.Now + MatchRules.MaxScheduleAhead, 14, 0, null, TestData.Now);

        Assert.Equal(TestData.Now + MatchRules.MaxScheduleAhead, match.StartsAt);
    }

    [Fact]
    public void Create_BeyondTheScheduleLimit_Throws()
    {
        var startsAt = TestData.Now + MatchRules.MaxScheduleAhead + TestData.Tick;

        var ex = Assert.Throws<DomainException>(() =>
            Match.Create(TestData.Organizer, 1, MatchType.Mixed, startsAt, 14, 0, null, TestData.Now));
        Assert.Equal("match.start_too_far", ex.Code);
        Assert.Equal(DomainErrorKind.Validation, ex.Kind);
    }

    // Karar 7: times are stored in UTC. A local time (+03:00) keeps its instant but loses the offset.
    [Fact]
    public void Create_WithALocalOffset_StoresTheSameInstantInUtc()
    {
        var istanbul = new DateTimeOffset(2026, 11, 3, 20, 0, 0, TimeSpan.FromHours(3));

        var match = Match.Create(TestData.Organizer, 1, MatchType.Mixed, istanbul, 14, 0, null, TestData.Now);

        Assert.Equal(TimeSpan.Zero, match.StartsAt.Offset);
        Assert.Equal(new DateTimeOffset(2026, 11, 3, 17, 0, 0, TimeSpan.Zero), match.StartsAt);
    }

    [Fact]
    public void Create_TrimsTheDescription_AndBlankMeansNone()
    {
        Assert.Equal("Kramponsuz gelmeyin.", Create(description: "  Kramponsuz gelmeyin. ").Description);
        Assert.Null(Create(description: "   ").Description);
        Assert.Null(Create((string?)null).Description);
    }

    [Fact]
    public void Create_DescriptionAtTheLimit_Succeeds_OneMoreThrows()
    {
        Assert.Equal(MatchRules.MaxDescriptionLength, Create(description: new string('a', MatchRules.MaxDescriptionLength)).Description!.Length);

        var ex = Assert.Throws<DomainException>(() => Create(description: new string('a', MatchRules.MaxDescriptionLength + 1)));
        Assert.Equal("match.description_too_long", ex.Code);
    }

    // Dilim 34: optional; "not written" is not the same as free.
    [Theory]
    [InlineData(null)]
    [InlineData(MatchRules.MinPricePerPlayer)]
    [InlineData(MatchRules.MaxPricePerPlayer)]
    public void Create_KeepsThePricePerPlayer(int? price) =>
        Assert.Equal(price, Create(price).PricePerPlayer);

    [Theory]
    [InlineData(0)]
    [InlineData(-350)]
    [InlineData(MatchRules.MaxPricePerPlayer + 1)]
    public void Create_WithAPriceOutOfRange_Throws(int price) =>
        Assert.Equal("match.invalid_price", Assert.Throws<DomainException>(() => Create(price)).Code);

    private static Match Create(int? price) =>
        Match.Create(TestData.Organizer, 1, MatchType.Mixed, TestData.StartsAt, 14, 0, null, TestData.Now, price);

    private static Match Create(string? description) =>
        Match.Create(TestData.Organizer, 1, MatchType.Mixed, TestData.StartsAt, 14, 0, description, TestData.Now);

    [Theory]
    [InlineData(MatchRules.MinCapacity - 1)]
    [InlineData(MatchRules.MaxCapacity + 2)] // +2 keeps it even, so only the range rule can fail
    public void Create_WithCapacityOutOfRange_Throws(int capacity)
    {
        var ex = Assert.Throws<DomainException>(() => TestData.OpenMatch(capacity: capacity, externalPlayerCount: 0));
        Assert.Equal("match.invalid_capacity", ex.Code);
    }

    // Mixed matches are split into two teams, so 13 is rejected...
    [Fact]
    public void Create_MixedWithOddCapacity_Throws()
    {
        var ex = Assert.Throws<DomainException>(() => TestData.OpenMatch(capacity: 13, type: MatchType.Mixed));
        Assert.Equal("match.mixed_capacity_odd", ex.Code);
    }

    // ...but an opponent match counts only the organizer's own side, so 7 is fine.
    [Fact]
    public void Create_WithOpponentAndOddCapacity_Succeeds()
    {
        var match = TestData.OpenMatch(capacity: 7, externalPlayerCount: 0, type: MatchType.WithOpponent);

        Assert.Equal(7, match.Capacity);
    }

    [Fact]
    public void Create_WithUndefinedType_Throws()
    {
        var ex = Assert.Throws<DomainException>(() => TestData.OpenMatch(type: (MatchType)99));
        Assert.Equal("match.invalid_type", ex.Code);
    }

    [Fact]
    public void Create_WithNegativeExternalCount_Throws()
    {
        var ex = Assert.Throws<DomainException>(() => TestData.OpenMatch(externalPlayerCount: -1));
        Assert.Equal("match.invalid_external_count", ex.Code);
    }

    // Boundary: 13 external + organizer = 14 fills the match exactly; 14 external overflows it.
    [Fact]
    public void Create_WhenExternalPlayersFillTheRest_IsFull()
    {
        var match = TestData.OpenMatch(capacity: 14, externalPlayerCount: 13);

        Assert.True(match.IsFull);
    }

    [Fact]
    public void Create_WhenExternalPlayersLeaveNoRoomForOrganizer_ThrowsConflict()
    {
        var ex = Assert.Throws<DomainException>(() => TestData.OpenMatch(capacity: 14, externalPlayerCount: 14));
        Assert.Equal("match.capacity_exceeded", ex.Code);
        Assert.Equal(DomainErrorKind.Conflict, ex.Kind);
    }

    [Fact]
    public void Create_WithEmptyOrganizer_Throws()
    {
        var ex = Assert.Throws<DomainException>(() =>
            Match.Create(
                Guid.Empty,
                1,
                MatchType.Mixed,
                TestData.StartsAt,
                14,
                0,
                null,
                TestData.Now));

        Assert.Equal("match.organizer_required", ex.Code);
    }
}