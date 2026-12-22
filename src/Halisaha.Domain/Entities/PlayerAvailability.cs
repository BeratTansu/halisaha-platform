using Halisaha.Domain.Common;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Domain.Entities;

/// <summary>
/// What the player chose in the "Müsait ol" form (Dilim 27). The days come as dates from the next seven days; the districts are
/// already checked against his province by the caller (that needs the database).
/// </summary>
public sealed record AvailabilityChoice(
    IReadOnlyCollection<DateOnly> Days,
    AvailabilitySlots Slots,
    PositionSet Positions,
    IReadOnlyCollection<int> DistrictIds,
    AvailabilityVisibility Visibility,
    bool Repeats);

/// <summary>
/// "Müsaitim" (Dilim 27): when, where and as what a player can play, and who may find him in the pool. One row per player; a new
/// choice replaces the old one (no history). It ends by itself: a one-off at the end of the last chosen day, a repeating one four
/// weeks after it was set or extended. Expired rows are deleted by the cleanup job. Whether he is busy at that time (D10) and
/// whether an organizer may invite him again (D7) are not stored: they are computed from the roster and the requests.
/// </summary>
public class PlayerAvailability
{
    public Guid UserId { get; private set; }

    public Weekdays Days { get; private set; }

    public AvailabilitySlots Slots { get; private set; }

    public PositionSet Positions { get; private set; }

    /// <summary>One to <see cref="AvailabilityWindow.MaxDistricts"/> districts of his province, the profile district first.</summary>
    public int[] DistrictIds { get; private set; } = [];

    public AvailabilityVisibility Visibility { get; private set; }

    public bool Repeats { get; private set; }

    /// <summary>UTC. After this moment he is not in the pool any more, whatever the days say.</summary>
    public DateTimeOffset ExpiresAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    private PlayerAvailability() { } // EF Core

    /// <param name="today">Today in Turkish time: the first day the form offers.</param>
    /// <param name="zone">The app's zone, to turn the last day into a UTC end.</param>
    public PlayerAvailability(Guid userId, AvailabilityChoice choice, DateOnly today, TimeZoneInfo zone, DateTimeOffset now)
    {
        if (userId == Guid.Empty)
        {
            throw new ArgumentException("UserId is required.", nameof(userId));
        }

        UserId = userId;
        CreatedAt = now;
        Apply(choice, today, zone, now);
    }

    /// <summary>The player sends the form again: everything is replaced, the four weeks start again if it repeats.</summary>
    public void Replace(AvailabilityChoice choice, DateOnly today, TimeZoneInfo zone, DateTimeOffset now) =>
        Apply(choice, today, zone, now);

    /// <summary>"Uzat": another four weeks from now. Only a repeating availability can be extended (409).</summary>
    public void Extend(DateTimeOffset now)
    {
        if (!Repeats)
        {
            throw DomainException.Conflict("availability.not_repeating", "Only a weekly availability can be extended.");
        }

        ExpiresAt = now + AvailabilityWindow.RepeatDuration;
        UpdatedAt = now;
    }

    public bool IsActive(DateTimeOffset now) => ExpiresAt > now;

    /// <summary>
    /// Does his time cover a match that starts at <paramref name="startsAt"/>? The day and part of the day in Turkish time, and
    /// before the end. A one-off means the dates he chose, so it never covers a day before the one he saved it on: saved Monday
    /// 00:10 for next Sunday night, it must not cover Monday 02:00, which still counts as last Sunday's night (Dilim 28). A weekly
    /// one means every such day, the running night included. Place, position and whether he is busy are separate questions.
    /// </summary>
    public bool Covers(DateTimeOffset startsAt, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        if (startsAt >= ExpiresAt)
        {
            return false;
        }

        var (day, slot) = AvailabilityWindow.WhenOf(TimeZoneInfo.ConvertTime(startsAt, zone));
        if (!Repeats && day < DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(UpdatedAt, zone).DateTime))
        {
            return false;
        }

        return (Days & AvailabilityWindow.DayOf(day.DayOfWeek)) != 0 && (Slots & slot) != 0;
    }

    /// <summary>The dates in the next seven days he is available on (for the status strip and the form).</summary>
    public IReadOnlyList<DateOnly> UpcomingDays(DateOnly today, TimeZoneInfo zone)
    {
        ArgumentNullException.ThrowIfNull(zone);
        return [.. Enumerable.Range(0, AvailabilityWindow.DaysAhead)
            .Select(today.AddDays)
            .Where(day => (Days & AvailabilityWindow.DayOf(day.DayOfWeek)) != 0)
            .Where(day => StartOf(day, zone) < ExpiresAt)];
    }

    private static DateTimeOffset StartOf(DateOnly day, TimeZoneInfo zone)
    {
        var start = day.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(start, zone.GetUtcOffset(start));
    }

    private void Apply(AvailabilityChoice choice, DateOnly today, TimeZoneInfo zone, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(choice);
        ArgumentNullException.ThrowIfNull(zone);

        var days = choice.Days.Distinct().ToList();
        if (days.Count == 0)
        {
            throw Invalid("availability.no_days", "Choose at least one day.");
        }

        if (days.Any(d => d < today || d >= today.AddDays(AvailabilityWindow.DaysAhead)))
        {
            throw Invalid("availability.day_out_of_range", "Days must be today or within the next six days.");
        }

        if (choice.Slots == AvailabilitySlots.None || (choice.Slots & ~AvailabilitySlots.Any) != 0)
        {
            throw Invalid("availability.invalid_slots", "Choose a part of the day.");
        }

        if (choice.Positions == PositionSet.None || (choice.Positions & ~PositionSet.Any) != 0)
        {
            throw Invalid("availability.invalid_positions", "Choose a position.");
        }

        var districts = choice.DistrictIds.ToList();
        if (districts.Count is 0 or > AvailabilityWindow.MaxDistricts || districts.Distinct().Count() != districts.Count)
        {
            throw Invalid("availability.invalid_districts", $"Choose one to {AvailabilityWindow.MaxDistricts} different districts.");
        }

        if (!Enum.IsDefined(choice.Visibility))
        {
            throw Invalid("availability.invalid_visibility", "Unknown visibility.");
        }

        Days = days.Aggregate(Weekdays.None, (all, day) => all | AvailabilityWindow.DayOf(day.DayOfWeek));
        Slots = choice.Slots;
        Positions = choice.Positions;
        DistrictIds = [.. districts];
        Visibility = choice.Visibility;
        Repeats = choice.Repeats;
        ExpiresAt = choice.Repeats ? now + AvailabilityWindow.RepeatDuration : AvailabilityWindow.EndOf(days.Max(), choice.Slots, zone);
        UpdatedAt = now;
    }

    private static DomainException Invalid(string code, string message) => DomainException.Validation(code, message);
}
