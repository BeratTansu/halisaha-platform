using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 17: +1'e ad ve pozisyon (G1–G6) ve sahadaki yeri ("+1" kararı A).</summary>
public class GuestTests
{
    private static readonly Guid Ahmet = TestData.Organizer;
    private static readonly DateTimeOffset Now = TestData.Now;

    private static Match WithGuests(params GuestEntry[] guests) =>
        Match.Create(Ahmet, venueId: 1, MatchType.Mixed, TestData.StartsAt, 14, guests, null, Now);

    private static IReadOnlyList<MatchGuest> Ordered(Match match) => [.. match.Guests.OrderBy(g => g.Ordinal)];

    // ---- G2: ad yalnızca kısa hâliyle ----

    [Theory]
    [InlineData("Eren Erkul", "Eren E.")]
    [InlineData("  Eren   Erkul  ", "Eren E.")]
    [InlineData("eren erkul", "eren E.")]
    [InlineData("Mehmet Ali Kaya", "Mehmet Ali K.")]
    [InlineData("ali ince", "ali İ.")]
    [InlineData("Cem ışık", "Cem I.")]
    [InlineData("D'Angelo Rossi", "D'Angelo R.")]
    [InlineData("Eren", "Eren")]
    [InlineData("Can-Ali Öz", "Can-Ali Ö.")]
    [InlineData("Eren E.", "Eren E.")] // saklı kısa ad geri gelirse değişmez
    public void Name_IsShortenedToFirstNameAndInitial(string raw, string stored) =>
        Assert.Equal(stored, GuestNames.Shorten(raw));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void BlankName_MeansNoName(string? raw) => Assert.Null(GuestNames.Shorten(raw));

    [Theory]
    [InlineData("E")]
    [InlineData("Eren 2")]
    [InlineData("Eren <b>")]
    [InlineData("..")]
    [InlineData("Eren .")]
    [InlineData("Abcdefghij Klmnopqrst Uvwxyzabcd")] // 32 karakter
    public void BadName_Is400(string raw) =>
        Assert.Equal("guest.invalid_name", Assert.Throws<DomainException>(() => GuestNames.Shorten(raw)).Code);

    // ---- G1: +1'ler satır, sayı onlardan ----

    [Fact]
    public void Create_KeepsEachGuest_InOrder_AndCountsThem()
    {
        var match = WithGuests(new GuestEntry(null, "Eren Erkul", Position.Goalkeeper), GuestEntry.Anonymous);

        var guests = Ordered(match);
        Assert.Equal(2, match.ExternalPlayerCount);
        Assert.Equal(11, match.MissingPlayers);
        Assert.Equal(("Eren E.", Position.Goalkeeper, 1), (guests[0].DisplayName, guests[0].Position, guests[0].Ordinal));
        Assert.Equal(((string?)null, (Position?)null, 2), (guests[1].DisplayName, guests[1].Position, guests[1].Ordinal));
    }

    [Fact]
    public void Create_TheOldCount_StillMakesNamelessGuests()
    {
        var match = Match.Create(Ahmet, 1, MatchType.Mixed, TestData.StartsAt, 14, 3, null, Now);

        Assert.Equal(3, match.Guests.Count);
        Assert.All(match.Guests, g => Assert.Null(g.DisplayName));
    }

    [Fact]
    public void Create_AnIdOnANewMatch_Is409() =>
        Assert.Equal("match.guest_not_found", Assert.Throws<DomainException>(() => WithGuests(new GuestEntry(Guid.NewGuid(), null, null))).Code);

    [Fact]
    public void Create_TooManyGuests_IsTheUsualCapacityError() =>
        Assert.Equal("match.capacity_exceeded",
            Assert.Throws<DomainException>(() => WithGuests([.. Enumerable.Repeat(GuestEntry.Anonymous, 14)])).Code);

    // ---- G6: liste güncellemesi ----

    [Fact]
    public void Update_KeepsRenamesRemovesAndAdds_ByWhatTheOrganizerSent()
    {
        var match = WithGuests(new GuestEntry(null, "Eren Erkul", null), new GuestEntry(null, "Kaan Tok", null), GuestEntry.Anonymous);
        var (eren, kaan, third) = (Ordered(match)[0], Ordered(match)[1], Ordered(match)[2]);

        // Kaan gelmiyor (listede yok); Eren'in pozisyonu belli oldu; adsız +1'in adı Can; bir de yeni biri.
        match.UpdateCapacity(Ahmet, 14, [new(eren.Id, "Eren Erkul", Position.Defender), new(third.Id, "Can Öz", null), new(null, null, null)], Now);

        var guests = Ordered(match);
        Assert.DoesNotContain(kaan, guests);
        Assert.Equal([eren.Id, third.Id], guests.Take(2).Select(g => g.Id));
        Assert.Equal((Position?)Position.Defender, guests[0].Position);
        Assert.Equal("Can Ö.", guests[1].DisplayName);
        Assert.Equal(4, guests[2].Ordinal); // yeni +1 yeni numara alır; silinenin numarası boş kalır
    }

    [Fact]
    public void Update_AGuestThatIsGone_Is409_AndNothingChanges()
    {
        var match = WithGuests(new GuestEntry(null, "Eren Erkul", null));

        var error = Assert.Throws<DomainException>(() =>
            match.UpdateCapacity(Ahmet, 12, [new(Guid.NewGuid(), "Kaan Tok", null)], Now));

        Assert.Equal("match.guest_not_found", error.Code);
        Assert.Equal((14, "Eren E."), (match.Capacity, Assert.Single(match.Guests).DisplayName));
    }

    [Fact]
    public void Update_TheSameGuestTwice_Is400()
    {
        var match = WithGuests(GuestEntry.Anonymous);
        var id = match.Guests.Single().Id;

        Assert.Equal("match.duplicate_guest",
            Assert.Throws<DomainException>(() => match.UpdateCapacity(Ahmet, 14, [new(id, null, null), new(id, null, null)], Now)).Code);
    }

    [Fact]
    public void Update_ByCount_KeepsTheFirstOnes()
    {
        var match = WithGuests(new GuestEntry(null, "Eren Erkul", null), new GuestEntry(null, "Kaan Tok", null));

        match.UpdateCapacity(Ahmet, 14, 1, Now);
        Assert.Equal("Eren E.", Assert.Single(match.Guests).DisplayName);

        match.UpdateCapacity(Ahmet, 14, 3, Now);
        Assert.Equal(["Eren E.", null, null], Ordered(match).Select(g => g.DisplayName));
    }

    [Fact]
    public void Update_ByANonOrganizer_Is403_BeforeTheList()
    {
        var match = WithGuests();

        Assert.Equal("match.not_organizer",
            Assert.Throws<DomainException>(() => match.UpdateCapacity(TestData.Mert, 14, [new(Guid.NewGuid(), null, null)], Now)).Code);
    }

    // ---- "+1" kararı A: sahadaki yeri saklanır ----

    [Fact]
    public void ArrangeLineup_PlacesAGuest_LikeAPlayer_AndResetClearsIt()
    {
        var match = WithGuests(new GuestEntry(null, "Eren Erkul", Position.Goalkeeper));
        var eren = match.Guests.Single();
        var plan = new LineupPlan(new Formation(3, 2, 1), new Formation(3, 2, 1), [], [new GuestPlacement(eren.Id, Team.B, Position.Forward, 0)]);

        match.ArrangeLineup(Ahmet, plan, Now);
        Assert.Equal((Team.B, Position.Forward, 0), (eren.Team!.Value, eren.Line!.Value, eren.SlotOrder!.Value));

        match.ResetLineup(Ahmet, Now);
        Assert.Null(eren.Line);
    }

    [Fact]
    public void ArrangeLineup_AGuestAndAPlayerOnTheSameSpot_Is400()
    {
        var match = WithGuests(GuestEntry.Anonymous);
        var plan = new LineupPlan(new Formation(3, 2, 1), new Formation(3, 2, 1),
            [new LineupPlacement(Ahmet, Team.A, Position.Midfielder, 0)],
            [new GuestPlacement(match.Guests.Single().Id, Team.A, Position.Midfielder, 0)]);

        Assert.Equal("lineup.slot_taken", Assert.Throws<DomainException>(() => match.ArrangeLineup(Ahmet, plan, Now)).Code);
    }

    [Fact]
    public void ArrangeLineup_AGuestNoLongerInTheMatch_Is409()
    {
        var match = WithGuests();
        var plan = new LineupPlan(new Formation(3, 2, 1), new Formation(3, 2, 1), [], [new GuestPlacement(Guid.NewGuid(), Team.A, Position.Forward, 0)]);

        Assert.Equal("lineup.roster_changed", Assert.Throws<DomainException>(() => match.ArrangeLineup(Ahmet, plan, Now)).Code);
    }

    [Fact]
    public void ArrangeLineup_WithOpponent_AGuestOnTheirHalf_Is400()
    {
        var match = Match.Create(Ahmet, 1, MatchType.WithOpponent, TestData.StartsAt, 7, [GuestEntry.Anonymous], null, Now);
        var plan = new LineupPlan(new Formation(3, 2, 1), null, [], [new GuestPlacement(match.Guests.Single().Id, Team.B, Position.Forward, 0)]);

        Assert.Equal("lineup.opponent_half", Assert.Throws<DomainException>(() => match.ArrangeLineup(Ahmet, plan, Now)).Code);
    }

    [Fact]
    public void ArrangeLineup_ATeamFullOfPlayersAndGuests_Is400()
    {
        var match = Match.Create(Ahmet, 1, MatchType.Mixed, TestData.StartsAt, 4, [GuestEntry.Anonymous, GuestEntry.Anonymous], null, Now);
        var guests = Ordered(match);
        var plan = new LineupPlan(new Formation(1, 0, 0), new Formation(1, 0, 0),
            [new LineupPlacement(Ahmet, Team.A, Position.Goalkeeper, 0)],
            [new GuestPlacement(guests[0].Id, Team.A, Position.Defender, 0), new GuestPlacement(guests[1].Id, Team.A, Position.Defender, 1)]);

        Assert.Equal("lineup.team_full", Assert.Throws<DomainException>(() => match.ArrangeLineup(Ahmet, plan, Now)).Code);
    }

    [Fact]
    public void SmallerTeams_ClearATeamsGuestPlacesToo_WhenTheyNoLongerFit()
    {
        var match = WithGuests(GuestEntry.Anonymous, GuestEntry.Anonymous);
        var guests = Ordered(match);
        match.ArrangeLineup(Ahmet, new LineupPlan(new Formation(3, 2, 1), new Formation(3, 2, 1),
            [new LineupPlacement(Ahmet, Team.A, Position.Goalkeeper, 0)],
            [new GuestPlacement(guests[0].Id, Team.A, Position.Defender, 0), new GuestPlacement(guests[1].Id, Team.A, Position.Defender, 1)]), Now);

        match.UpdateTeamSize(Ahmet, 2, 2, Now); // takım 2 kişi: A'da 3 kişi sığmaz

        Assert.All(match.Guests, g => Assert.Null(g.Team));
        Assert.Null(match.Participations.Single().Team);
    }

    // ---- G4: saha kuralı ----

    [Fact]
    public void Lineup_AGuestKeeper_TakesTheGoal_BeforeAnApplyingKeeper()
    {
        var players = new[] { new LineupPlayer(0, Position.Midfielder, null), new LineupPlayer(1, Position.Goalkeeper, null) };

        var lineup = Lineups.Arrange(MatchType.WithOpponent, 7, [new LineupGuest(0, Position.Goalkeeper)], players);

        var goal = lineup.Teams[0].Slots.Single(s => s.Line == Position.Goalkeeper);
        Assert.Equal((true, (int?)0, (int?)null), (goal.IsExternal, goal.GuestIndex, goal.PlayerIndex));
        Assert.Contains(lineup.Teams[0].Slots, s => s.PlayerIndex == 1 && s.Line == Position.Defender); // en yakın hat
    }

    [Fact]
    public void Lineup_NamelessGuests_FillTheRemainingSpots_LikeBefore()
    {
        var lineup = Lineups.Arrange(MatchType.WithOpponent, 7, [new LineupGuest(0, null), new LineupGuest(1, null)], [new LineupPlayer(0, Position.Forward, null)]);

        var guestLines = lineup.Teams[0].Slots.Where(s => s.IsExternal).Select(s => (s.Line, s.GuestIndex)).ToList();
        Assert.Equal([(Position.Midfielder, (int?)0), (Position.Midfielder, (int?)1)], guestLines);
        Assert.False(lineup.IsManual);
    }

    [Fact]
    public void Lineup_TheOrganizersSpotForAGuest_IsKept()
    {
        var lineup = Lineups.Arrange(MatchType.Mixed, 14,
            [new LineupGuest(0, Position.Goalkeeper, Team.B, Position.Forward, 0)], [new LineupPlayer(0, Position.Forward, null)]);

        var teamB = lineup.Teams.Single(t => t.Team == Team.B);
        Assert.Equal((int?)0, teamB.Slots.Single(s => s.Line == Position.Forward).GuestIndex);
        Assert.True(lineup.IsManual);
    }

    [Fact]
    public void Lineup_Mixed_PositionedGuests_AreSharedAcrossTheTeams()
    {
        var guests = new[] { new LineupGuest(0, Position.Goalkeeper), new LineupGuest(1, Position.Goalkeeper) };

        var lineup = Lineups.Arrange(MatchType.Mixed, 14, guests, [new LineupPlayer(0, Position.Midfielder, null)]);

        Assert.All(lineup.Teams, t => Assert.True(t.Slots.Single(s => s.Line == Position.Goalkeeper).IsExternal));
    }
}
