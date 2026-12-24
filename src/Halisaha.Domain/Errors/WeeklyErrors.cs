using Halisaha.Domain.Common;

namespace Halisaha.Domain.Errors;

/// <summary>Haftalık maçın hataları (Dilim 35).</summary>
public static class WeeklyErrors
{
    /// <summary>Yeni haftanın maçı açıldı: tekrar artık onun üzerinde açılıp kapanır.</summary>
    public static DomainException NextAlreadyOpened() =>
        DomainException.Conflict("match.next_week_opened", "Next week's match is already open; change the repetition there.");

    public static DomainException TooLate() =>
        DomainException.Conflict("match.weekly_window_closed", "This match is too old to repeat; create a new one.");
}
