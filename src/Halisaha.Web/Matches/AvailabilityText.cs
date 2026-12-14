using Halisaha.Web.Api;

namespace Halisaha.Web.Matches;

/// <summary>"Müsaitim" metinleri (Dilim 27). Kültür verisine dayanmaz (tarayıcıda yüklenmeyebilir): gün adları elle.</summary>
public static class AvailabilityText
{
    private static readonly string[] ShortDays = ["Paz", "Pzt", "Sal", "Çar", "Per", "Cum", "Cmt"];

    /// <summary>Formdaki gün çipi: "Bugün", "Yarın", sonra kısa gün adı.</summary>
    public static string DayChip(DateOnly day, DateOnly today) =>
        day == today ? "Bugün" : day == today.AddDays(1) ? "Yarın" : ShortDays[(int)day.DayOfWeek];

    public static string Slot(AvailabilitySlot slot) => slot switch
    {
        AvailabilitySlot.Day => "Gündüz",
        AvailabilitySlot.Evening => "Akşam 17–21",
        AvailabilitySlot.Night => "Gece 21+",
        AvailabilitySlot.Any => "Fark etmez",
        _ => slot.ToString(),
    };

    public static string Position(PositionChoice position) => position switch
    {
        PositionChoice.Goalkeeper => "Kaleci",
        PositionChoice.Defender => "Defans",
        PositionChoice.Midfielder => "Orta saha",
        PositionChoice.Forward => "Forvet",
        PositionChoice.Any => "Fark etmez",
        _ => position.ToString(),
    };

    public static PositionChoice Of(Forms.Position position) => position switch
    {
        Forms.Position.Goalkeeper => PositionChoice.Goalkeeper,
        Forms.Position.Defender => PositionChoice.Defender,
        Forms.Position.Midfielder => PositionChoice.Midfielder,
        _ => PositionChoice.Forward,
    };

    /// <summary>Şeridin başlığı: "Müsaitsin · kaleci" ya da "Müsaitsin · kaleci, defans"; fark etmezse yalnızca "Müsaitsin".</summary>
    public static string Title(MyAvailability availability)
    {
        ArgumentNullException.ThrowIfNull(availability);
        var positions = availability.Positions.Where(p => p != PositionChoice.Any).Select(p => Lower(Position(p))).ToList();
        return positions.Count == 0 ? "Müsaitsin" : $"Müsaitsin · {string.Join(", ", positions)}";
    }

    /// <summary>"Per, Cmt · akşam, gece · Kadıköy, Üsküdar · Her hafta, 12 gün kaldı".</summary>
    public static string Details(MyAvailability availability, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(availability);
        var days = string.Join(", ", availability.Days.Select(d => ShortDays[(int)d.DayOfWeek]));
        var slots = availability.Slots.Contains(AvailabilitySlot.Any)
            ? "her saat"
            : string.Join(", ", availability.Slots.Select(s => s switch
            {
                AvailabilitySlot.Day => "gündüz",
                AvailabilitySlot.Evening => "akşam",
                _ => "gece",
            }));
        var districts = string.Join(", ", availability.Districts.Select(d => d.Name));
        var left = Remaining(availability.ExpiresAt - now);
        return string.Join(" · ", new[] { days, slots, districts, availability.Repeats ? $"Her hafta, {left}" : left }.Where(s => s.Length > 0));
    }

    /// <summary>"12 gün kaldı", "5 saat kaldı", "az kaldı".</summary>
    public static string Remaining(TimeSpan left) => left.TotalDays >= 2
        ? $"{(int)left.TotalDays} gün kaldı"
        : left.TotalHours >= 1 ? $"{(int)left.TotalHours} saat kaldı" : "az kaldı";

    private static string Lower(string text) => text.Replace('I', 'ı').Replace('İ', 'i').ToLowerInvariant();
}
