using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Tests;

/// <summary>Dilim 27: "müsaitim" (D1–D3), gün dilimleri, süre ve "Uzat".</summary>
public sealed class AvailabilityTests
{
    private static readonly TimeZoneInfo Turkey = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    // Bugün 14 Aralık 2026 pazartesi, Türkiye saatiyle 11:00 (UTC 08:00).
    private static readonly DateOnly Today = new(2026, 12, 14);
    private static readonly DateTimeOffset Now = new(2026, 12, 14, 8, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Thursday = new(2026, 12, 17);
    private const int Kadikoy = 34023;
    private const int Uskudar = 34031;

    private static AvailabilityChoice Choice(
        DateOnly[]? days = null,
        AvailabilitySlots slots = AvailabilitySlots.Evening,
        PositionSet positions = PositionSet.Goalkeeper,
        int[]? districts = null,
        AvailabilityVisibility visibility = AvailabilityVisibility.Everyone,
        bool repeats = false) =>
        new(days ?? [Thursday], slots, positions, districts ?? [Kadikoy], visibility, repeats);

    private static PlayerAvailability Ahmet(AvailabilityChoice? choice = null) =>
        new(Guid.NewGuid(), choice ?? Choice(), Today, Turkey, Now);

    private static DateTimeOffset Local(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(3));

    [Theory]
    [InlineData(5, 59, 13, AvailabilitySlots.Night)] // pazartesi 05:59 hâlâ pazar gecesi
    [InlineData(6, 0, 14, AvailabilitySlots.Day)]
    [InlineData(16, 59, 14, AvailabilitySlots.Day)]
    [InlineData(17, 0, 14, AvailabilitySlots.Evening)]
    [InlineData(20, 59, 14, AvailabilitySlots.Evening)]
    [InlineData(21, 0, 14, AvailabilitySlots.Night)]
    [InlineData(0, 0, 13, AvailabilitySlots.Night)]
    public void WhenOf_UsesTheBoundaries_AndCountsTheSmallHoursAsTheNightBefore(int hour, int minute, int day, AvailabilitySlots slot)
    {
        var (date, part) = AvailabilityWindow.WhenOf(Local(14, hour, minute));

        Assert.Equal(new DateOnly(2026, 12, day), date);
        Assert.Equal(slot, part);
    }

    [Fact]
    public void OneOff_EndsAtTheMidnightAfterTheLastDay()
    {
        var ahmet = Ahmet(Choice(days: [Today, Thursday]));

        Assert.Equal(Local(18, 0), ahmet.ExpiresAt);
        Assert.Equal(Weekdays.Monday | Weekdays.Thursday, ahmet.Days);
        Assert.False(ahmet.Repeats);
    }

    [Fact]
    public void OneOff_WithTheNight_RunsUntilSixTheNextMorning()
    {
        var ahmet = Ahmet(Choice(slots: AvailabilitySlots.Night));

        Assert.Equal(Local(18, 6), ahmet.ExpiresAt);
        Assert.True(ahmet.Covers(Local(18, 1), Turkey)); // cuma 01:00 = perşembe gecesi
        Assert.False(ahmet.Covers(Local(18, 6), Turkey));
    }

    /// <summary>
    /// Dilim 28 (B7): pazartesi 00:10'da "gelecek pazar gecesi" seçilir. Pazartesi 02:00 maçı "pazar gecesi" sayılır, ama o pazar
    /// dündür: Ahmet onu seçmedi.
    /// </summary>
    [Fact]
    public void OneOff_SavedJustAfterMidnight_DoesNotCoverTheNightThatIsAlreadyRunning()
    {
        var ahmet = new PlayerAvailability(
            Guid.NewGuid(), Choice(days: [new DateOnly(2026, 12, 20)], slots: AvailabilitySlots.Night), Today, Turkey, Local(14, 0, 10));

        Assert.False(ahmet.Covers(Local(14, 2), Turkey)); // dünkü pazarın gecesi
        Assert.True(ahmet.Covers(Local(20, 23), Turkey)); // seçtiği pazar gecesi
        Assert.True(ahmet.Covers(Local(21, 2), Turkey)); // aynı gecenin devamı
    }

    [Fact]
    public void OneOff_ReplacedLater_CountsFromTheDayOfTheLastSave()
    {
        var ahmet = Ahmet();

        // Salı 00:10'da yeniden kaydeder: gelecek pazartesinin gecesi. İlk kayıt pazartesiydi, geçerli olan son kayıt.
        ahmet.Replace(
            Choice(days: [new DateOnly(2026, 12, 21)], slots: AvailabilitySlots.Night), new DateOnly(2026, 12, 15), Turkey, Local(15, 0, 10));

        Assert.False(ahmet.Covers(Local(15, 2), Turkey)); // dünkü pazartesinin gecesi
        Assert.True(ahmet.Covers(Local(22, 2), Turkey));
    }

    [Fact]
    public void OneOff_ForToday_CoversToday_WheneverItWasSaved()
    {
        var ahmet = new PlayerAvailability(
            Guid.NewGuid(), Choice(days: [Today], slots: AvailabilitySlots.Any), Today, Turkey, Local(14, 0, 10));

        Assert.True(ahmet.Covers(Local(14, 9), Turkey));
        Assert.True(ahmet.Covers(Local(15, 1), Turkey)); // bu gece
        Assert.False(ahmet.Covers(Local(14, 2), Turkey)); // dün gece
    }

    /// <summary>Haftalık olan "her pazar gecesi" demektir; gece yarısından sonra uzatmak süren geceyi elinden almaz.</summary>
    [Fact]
    public void Repeating_ExtendedJustAfterMidnight_StillCoversTheRunningNight()
    {
        var ahmet = Ahmet(Choice(days: [new DateOnly(2026, 12, 20)], slots: AvailabilitySlots.Night, repeats: true));

        ahmet.Extend(Local(21, 0, 10));

        Assert.True(ahmet.Covers(Local(21, 2), Turkey));
    }

    [Fact]
    public void Repeating_LastsFourWeeks_AndExtendStartsThemAgain()
    {
        var ahmet = Ahmet(Choice(repeats: true));
        Assert.Equal(Now.AddDays(28), ahmet.ExpiresAt);

        ahmet.Extend(Now.AddDays(10));

        Assert.Equal(Now.AddDays(38), ahmet.ExpiresAt);
        Assert.Equal(Now.AddDays(10), ahmet.UpdatedAt);
    }

    [Fact]
    public void Extend_IsAConflict_ForAOneOff()
    {
        var ahmet = Ahmet();

        var error = Assert.Throws<DomainException>(() => ahmet.Extend(Now));

        Assert.Equal("availability.not_repeating", error.Code);
        Assert.Equal(DomainErrorKind.Conflict, error.Kind);
    }

    [Fact]
    public void Covers_TheChosenDayAndPartOnly()
    {
        var ahmet = Ahmet();

        Assert.True(ahmet.Covers(Local(17, 21 - 1), Turkey)); // perşembe 20:00
        Assert.False(ahmet.Covers(Local(17, 21), Turkey)); // perşembe 21:00 gece
        Assert.False(ahmet.Covers(Local(16, 20), Turkey)); // çarşamba
        Assert.False(ahmet.Covers(Local(24, 20), Turkey)); // gelecek perşembe: tek seferlik bitti
    }

    [Fact]
    public void Repeating_CoversTheSameDayNextWeek_UntilItEnds()
    {
        var ahmet = Ahmet(Choice(repeats: true));

        Assert.True(ahmet.Covers(Local(24, 20), Turkey));
        Assert.True(ahmet.Covers(Local(31, 20), Turkey));
        Assert.False(ahmet.Covers(new DateTimeOffset(2027, 1, 14, 20, 0, 0, TimeSpan.FromHours(3)), Turkey)); // 4 haftadan sonra
    }

    [Fact]
    public void AnyPart_CoversDayEveningAndNight()
    {
        var ahmet = Ahmet(Choice(slots: AvailabilitySlots.Any));

        Assert.True(ahmet.Covers(Local(17, 9), Turkey));
        Assert.True(ahmet.Covers(Local(17, 18), Turkey));
        Assert.True(ahmet.Covers(Local(17, 23), Turkey));
    }

    [Fact]
    public void Replace_OverwritesEverything_AndKeepsCreatedAt()
    {
        var ahmet = Ahmet();
        var later = Now.AddHours(2);

        ahmet.Replace(
            Choice(days: [Today], slots: AvailabilitySlots.Day, positions: PositionSet.Any, districts: [Kadikoy, Uskudar],
                visibility: AvailabilityVisibility.KnownOnly, repeats: true),
            Today, Turkey, later);

        Assert.Equal(Weekdays.Monday, ahmet.Days);
        Assert.Equal(AvailabilitySlots.Day, ahmet.Slots);
        Assert.Equal(PositionSet.Any, ahmet.Positions);
        Assert.Equal([Kadikoy, Uskudar], ahmet.DistrictIds);
        Assert.Equal(AvailabilityVisibility.KnownOnly, ahmet.Visibility);
        Assert.Equal(later.AddDays(28), ahmet.ExpiresAt);
        Assert.Equal(Now, ahmet.CreatedAt);
        Assert.Equal(later, ahmet.UpdatedAt);
    }

    [Fact]
    public void UpcomingDays_AreTheChosenDates_BeforeTheEnd()
    {
        Assert.Equal([Thursday], Ahmet().UpcomingDays(Today, Turkey));
        Assert.Equal([Thursday], Ahmet(Choice(repeats: true)).UpcomingDays(Today, Turkey));
        Assert.Equal([Today, Thursday], Ahmet(Choice(days: [Thursday, Today])).UpcomingDays(Today, Turkey));
        Assert.Empty(Ahmet().UpcomingDays(new DateOnly(2026, 12, 18), Turkey)); // cuma: perşembe geçti
    }

    public static TheoryData<AvailabilityChoice, string> InvalidChoices => new()
    {
        { Choice(days: []), "availability.no_days" },
        { Choice(days: [Today.AddDays(-1)]), "availability.day_out_of_range" },
        { Choice(days: [Today.AddDays(7)]), "availability.day_out_of_range" },
        { Choice(slots: AvailabilitySlots.None), "availability.invalid_slots" },
        { Choice(slots: (AvailabilitySlots)8), "availability.invalid_slots" },
        { Choice(positions: PositionSet.None), "availability.invalid_positions" },
        { Choice(positions: (PositionSet)16), "availability.invalid_positions" },
        { Choice(districts: []), "availability.invalid_districts" },
        { Choice(districts: [1, 2, 3, 4]), "availability.invalid_districts" },
        { Choice(districts: [Kadikoy, Kadikoy]), "availability.invalid_districts" },
        { Choice(visibility: (AvailabilityVisibility)9), "availability.invalid_visibility" },
    };

    [Theory]
    [MemberData(nameof(InvalidChoices))]
    public void Choice_IsValidated(AvailabilityChoice choice, string code)
    {
        var error = Assert.Throws<DomainException>(() => Ahmet(choice));

        Assert.Equal(code, error.Code);
        Assert.Equal(DomainErrorKind.Validation, error.Kind);
    }

    [Fact]
    public void ThreeDistricts_AndTheLastOfTheSevenDays_AreAllowed()
    {
        var ahmet = Ahmet(Choice(days: [Today.AddDays(6)], districts: [1, 2, 3]));

        Assert.Equal(3, ahmet.DistrictIds.Length);
        Assert.Equal(Local(21, 0), ahmet.ExpiresAt);
    }

    [Fact]
    public void IsActive_UntilTheEnd()
    {
        var ahmet = Ahmet();

        Assert.True(ahmet.IsActive(Local(17, 23, 59)));
        Assert.False(ahmet.IsActive(Local(18, 0)));
    }

    [Theory]
    [InlineData(Position.Goalkeeper, PositionSet.Goalkeeper)]
    [InlineData(Position.Defender, PositionSet.Defender)]
    [InlineData(Position.Midfielder, PositionSet.Midfielder)]
    [InlineData(Position.Forward, PositionSet.Forward)]
    public void PositionSet_HasABitPerLine(Position line, PositionSet set)
    {
        Assert.Equal(set, AvailabilityWindow.Of(line));
        Assert.Equal([line], AvailabilityWindow.LinesOf(set));
    }
}
