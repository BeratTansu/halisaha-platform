using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 20: öneri puanı (karar 20-4), gerekçe sırası (20-5), alışkanlık ve davet önerisinin kuralı.</summary>
public sealed class MatchFitTests
{
    private const int Kadikoy = 34023;
    private const int Kartal = 34024;
    private const int Istanbul = 34;
    private const int Burdur = 15;
    private const int BurdurMerkez = 15009;

    // Ahmet: Kadıköy'de oturan, seviyesi 3 olan orta saha; alışkanlığı yok.
    private static FitPlayer Ahmet(Position position = Position.Midfielder, double strength = 3, params DaySlot[] slots) =>
        new(Kadikoy, Istanbul, position, strength, slots);

    // Kartal'da, kalecisi olan, ortalaması 3 olan, 5 eksikli, akşam bir maç; Ahmet kimseyi tanımıyor.
    private static FitMatch Game(
        int district = Kartal, int province = Istanbul, DaySlot slot = DaySlot.Evening, int missing = 5,
        bool hasGoalkeeper = true, double? average = 3, int known = 0) =>
        new(district, province, slot, missing, hasGoalkeeper, average, known);

    [Fact]
    public void Score_AddsEverySignal_WhenEverythingFits()
    {
        var keeper = Ahmet(Position.Goalkeeper, 3, DaySlot.Evening, DaySlot.Evening, DaySlot.Night);

        var fit = MatchFit.Score(keeper, Game(district: Kadikoy, missing: 1, hasGoalkeeper: false, known: 2));

        Assert.Equal(30 + 20 + 20 + 10 + 10 + 10, fit.Points);
        Assert.Equal(
            [FitReason.SameDistrict, FitReason.GoalkeeperNeeded, FitReason.SimilarLevel, FitReason.KnowsSomeone, FitReason.UsualTime, FitReason.AlmostFull],
            fit.Reasons);
    }

    [Fact]
    public void Score_IsOnlyTheLevel_ForAStrangerInAnotherDistrictOfAnotherProvince()
    {
        var fit = MatchFit.Score(Ahmet(), Game(district: BurdurMerkez, province: Burdur));

        Assert.Equal(MatchFit.SimilarLevelPoints, fit.Points);
        Assert.Equal([FitReason.SimilarLevel], fit.Reasons);
    }

    [Theory]
    [InlineData(Kadikoy, Istanbul, 30, FitReason.SameDistrict)]
    [InlineData(Kartal, Istanbul, 10, FitReason.SameProvince)]
    public void Score_GivesTheDistrictOrElseTheProvince_NeverBoth(int district, int province, int points, FitReason reason)
    {
        var fit = MatchFit.Score(Ahmet(), Game(district, province, average: null));

        Assert.Equal(points, fit.Points);
        Assert.Equal([reason], fit.Reasons);
    }

    [Theory]
    [InlineData(3.0, 20)]   // aynı
    [InlineData(4.0, 20)]   // tam 1 fark: hâlâ yakın
    [InlineData(4.5, 10)]   // 1'den fazla, 2'ye kadar: yarı puan
    [InlineData(1.0, 10)]   // tam 2 fark, aşağı yönde
    [InlineData(5.5, 0)]    // 2'den fazla: hiç
    public void Score_RewardsALevelCloseToTheRoster(double average, int points)
    {
        var fit = MatchFit.Score(Ahmet(strength: 3), Game(province: Burdur, average: average));

        Assert.Equal(points, fit.Points);
        Assert.Equal(points > 0, fit.Reasons.Contains(FitReason.SimilarLevel));
    }

    [Fact]
    public void Score_SkipsTheLevel_WhenTheRosterStrengthIsUnknown()
    {
        var fit = MatchFit.Score(Ahmet(), Game(province: Burdur, average: null));

        Assert.Equal(0, fit.Points);
        Assert.Empty(fit.Reasons);
    }

    [Theory]
    [InlineData(Position.Goalkeeper, false, true)]   // kalecisiz maça kaleci: lazım
    [InlineData(Position.Goalkeeper, true, false)]   // kalecisi var: yok
    [InlineData(Position.Forward, false, false)]     // kalecisiz maça forvet: kaleci sinyali yok
    public void Score_AsksForAGoalkeeper_OnlyWhenTheRosterHasNone(Position position, bool hasGoalkeeper, bool needed)
    {
        var fit = MatchFit.Score(Ahmet(position), Game(province: Burdur, average: null, hasGoalkeeper: hasGoalkeeper));

        Assert.Equal(needed ? MatchFit.GoalkeeperPoints : 0, fit.Points);
    }

    [Theory]
    [InlineData(0, 0)]   // dolu maç (filtre zaten almaz): dolmak üzere değil
    [InlineData(1, 10)]
    [InlineData(2, 10)]
    [InlineData(3, 0)]
    public void Score_MarksAMatchAlmostFull_WithOneOrTwoMissing(int missing, int points) =>
        Assert.Equal(points, MatchFit.Score(Ahmet(), Game(province: Burdur, average: null, missing: missing)).Points);

    [Fact]
    public void Score_CountsKnowingSomeoneOnce_HoweverManyAreThere()
    {
        Assert.Equal(10, MatchFit.Score(Ahmet(), Game(province: Burdur, average: null, known: 1)).Points);
        Assert.Equal(10, MatchFit.Score(Ahmet(), Game(province: Burdur, average: null, known: 5)).Points);
    }

    [Fact]
    public void Score_ListsReasonsByWeight_ThenInTheirFixedOrder()
    {
        // Kaleci ve seviye ikisi de 20: enum sırası kaleciyi öne koyar. Aynı ilçe 30 ile en önde.
        var fit = MatchFit.Score(Ahmet(Position.Goalkeeper), Game(district: Kadikoy, hasGoalkeeper: false));

        Assert.Equal([FitReason.SameDistrict, FitReason.GoalkeeperNeeded, FitReason.SimilarLevel], fit.Reasons);
    }

    [Fact]
    public void Score_RanksTheKeeperlessMatchFirst_ForAhmetTheKeeper()
    {
        // Ahmet kaleci; iki maç da Kartal'da, aynı seviyede. Kalecisi olmayan üste çıkmalı (demo senaryosu).
        var keeper = Ahmet(Position.Goalkeeper);

        var withKeeper = MatchFit.Score(keeper, Game(hasGoalkeeper: true));
        var withoutKeeper = MatchFit.Score(keeper, Game(hasGoalkeeper: false));

        Assert.True(withoutKeeper.Points > withKeeper.Points);
        Assert.Equal(FitReason.GoalkeeperNeeded, withoutKeeper.Reasons[0]);
    }

    [Fact]
    public void Score_IsTheSameForTheSameInput() =>
        Assert.Equal(
            MatchFit.Score(Ahmet(Position.Goalkeeper, 3, DaySlot.Night, DaySlot.Night, DaySlot.Night), Game(hasGoalkeeper: false, slot: DaySlot.Night)),
            MatchFit.Score(Ahmet(Position.Goalkeeper, 3, DaySlot.Night, DaySlot.Night, DaySlot.Night), Game(hasGoalkeeper: false, slot: DaySlot.Night)),
            new FitScoreComparer());

    [Fact]
    public void Score_UsesTheUsualSlot_OnlyWhenItMatchesTheMatch()
    {
        var nightOwl = Ahmet(Position.Midfielder, 3, DaySlot.Night, DaySlot.Night, DaySlot.Evening);

        Assert.Equal(10, MatchFit.Score(nightOwl, Game(province: Burdur, average: null, slot: DaySlot.Night)).Points);
        Assert.Equal(0, MatchFit.Score(nightOwl, Game(province: Burdur, average: null, slot: DaySlot.Evening)).Points);
    }

    [Theory]
    [InlineData(new DaySlot[0], null)]                                                                     // hiç maç yok
    [InlineData(new[] { DaySlot.Night, DaySlot.Night }, null)]                                           // 3'ten az: tesadüf
    [InlineData(new[] { DaySlot.Night, DaySlot.Night, DaySlot.Morning }, DaySlot.Night)]                // 3'te 2
    [InlineData(new[] { DaySlot.Night, DaySlot.Evening, DaySlot.Morning }, null)]                       // dağınık
    [InlineData(new[] { DaySlot.Night, DaySlot.Night, DaySlot.Evening, DaySlot.Evening }, null)]        // 2'ye 2: karar yok
    [InlineData(new[] { DaySlot.Evening, DaySlot.Evening, DaySlot.Night, DaySlot.Morning }, DaySlot.Evening)] // tam yarısı yeter
    public void UsualSlot_NeedsThreeMatchesAndAClearHalf(DaySlot[] slots, DaySlot? expected) =>
        Assert.Equal(expected, MatchFit.UsualSlot(slots));

    [Theory]
    [InlineData(0, DaySlot.Morning)]
    [InlineData(11, DaySlot.Morning)]
    [InlineData(12, DaySlot.Afternoon)]
    [InlineData(16, DaySlot.Afternoon)]
    [InlineData(17, DaySlot.Evening)]
    [InlineData(20, DaySlot.Evening)]
    [InlineData(21, DaySlot.Night)]
    [InlineData(23, DaySlot.Night)]
    public void SlotOf_SplitsTheDayAtTwelveSeventeenAndTwentyOne(int hour, DaySlot slot) =>
        Assert.Equal(slot, MatchFit.SlotOf(new DateTimeOffset(2026, 12, 11, hour, 30, 0, TimeSpan.FromHours(3))));

    [Fact]
    public void VisibleToOrganizer_HidesEverythingThePlayerDidNotShowHim()
    {
        // Karar 20-5: seviye, ilçe ve saat alışkanlığı organizatöre etiket olarak gitmez.
        Assert.Equal([FitReason.GoalkeeperNeeded], MatchFit.VisibleToOrganizer.Order());
    }

    [Fact]
    public void EnsureCanSuggestInvitations_AllowsTheOrganizerOfAnOpenMatchOnly()
    {
        var match = TestData.OpenMatch();

        match.EnsureCanSuggestInvitations(TestData.Organizer, TestData.Now);

        var stranger = Assert.Throws<DomainException>(() => match.EnsureCanSuggestInvitations(TestData.Mert, TestData.Now));
        Assert.Equal("match.not_organizer", stranger.Code);

        var started = Assert.Throws<DomainException>(() => match.EnsureCanSuggestInvitations(TestData.Organizer, TestData.StartsAt));
        Assert.Equal("match.started", started.Code);

        var completed = TestData.CompletedMatch();
        var closed = Assert.Throws<DomainException>(() => completed.EnsureCanSuggestInvitations(TestData.Organizer, TestData.Now));
        Assert.Equal("match.not_open", closed.Code);
    }

    private sealed class FitScoreComparer : IEqualityComparer<FitScore>
    {
        public bool Equals(FitScore? x, FitScore? y) => x!.Points == y!.Points && x.Reasons.SequenceEqual(y.Reasons);

        public int GetHashCode(FitScore obj) => obj.Points;
    }
}
