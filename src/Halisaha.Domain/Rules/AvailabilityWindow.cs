using Halisaha.Domain.Enums;

namespace Halisaha.Domain.Rules;

/// <summary>
/// The calendar of "müsaitim" (Dilim 27): the one definition of the day parts and of how long an availability lasts. Everything
/// takes Turkish local time (the caller converts with the app's zone); the domain does not know the zone itself.
/// </summary>
public static class AvailabilityWindow
{
    /// <summary>The form offers today and the six days after it (D1).</summary>
    public const int DaysAhead = 7;

    /// <summary>The profile district plus at most two more (D2).</summary>
    public const int MaxDistricts = 3;

    /// <summary>"Her hafta tekrarla" lasts four weeks; "Uzat" starts the four weeks again (D1).</summary>
    public static readonly TimeSpan RepeatDuration = TimeSpan.FromDays(28);

    /// <summary>Day starts at 06:00, evening at 17:00, night at 21:00 (Turkish time).</summary>
    public const int DayStartsAt = 6;

    public const int EveningStartsAt = 17;

    public const int NightStartsAt = 21;

    public static Weekdays DayOf(DayOfWeek day) => (Weekdays)(1 << (int)day);

    public static PositionSet Of(Position line) => (PositionSet)(1 << ((int)line - 1));

    /// <summary>The lines in a set, goal first.</summary>
    public static IReadOnlyList<Position> LinesOf(PositionSet set) =>
        [.. Enum.GetValues<Position>().Where(line => (set & Of(line)) != 0)];

    /// <summary>
    /// Which availability day and part a local moment falls in. Before 06:00 it is still the night of the day before: a match
    /// that starts Friday 01:00 is "Thursday night".
    /// </summary>
    public static (DateOnly Day, AvailabilitySlots Slot) WhenOf(DateTimeOffset local)
    {
        var date = DateOnly.FromDateTime(local.DateTime);
        return local.Hour switch
        {
            < DayStartsAt => (date.AddDays(-1), AvailabilitySlots.Night),
            < EveningStartsAt => (date, AvailabilitySlots.Day),
            < NightStartsAt => (date, AvailabilitySlots.Evening),
            _ => (date, AvailabilitySlots.Night),
        };
    }

    /// <summary>
    /// When a one-off availability ends: the midnight after the last chosen day, or 06:00 the morning after if the night is
    /// chosen (the night of the last day runs until then). Returned in UTC.
    /// </summary>
    public static DateTimeOffset EndOf(DateOnly lastDay, AvailabilitySlots slots, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        var end = lastDay.AddDays(1).ToDateTime(new TimeOnly((slots & AvailabilitySlots.Night) != 0 ? DayStartsAt : 0, 0));
        return new DateTimeOffset(end, zone.GetUtcOffset(end)).ToUniversalTime();
    }
}
