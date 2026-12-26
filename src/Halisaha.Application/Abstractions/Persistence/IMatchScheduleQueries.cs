namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Saati gelince yapılacaklar (Dilim 35): haftalık maç ve hatırlatma. Yalnızca okur, hiçbir şeyi izlemez.</summary>
public interface IMatchScheduleQueries
{
    /// <summary>Haftayanın maçı açılacak olanlar: tekrar açık ve maç <paramref name="startedBefore"/> ya da daha önce başlamış.</summary>
    Task<IReadOnlyList<Guid>> ListWeeklyDueAsync(DateTimeOffset startedBefore, CancellationToken cancellationToken);

    /// <summary>
    /// Yeni haftayı açmak için maçın dışından gerekenler; maç yoksa <c>null</c>. Başlamış maçın kadrosu değişmediği için maç kilidinden
    /// önce okunabilir (profil kilitleri kimin kilitleneceğini bilmek ister).
    /// </summary>
    Task<WeeklyPlan?> GetWeeklyPlanAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Hatırlatması gelmiş maçlar: açık, <paramref name="now"/>'dan sonra ve <paramref name="until"/>'e kadar başlayacak, hatırlatılmamış ve
    /// hatırlatma anından önce açılmış.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListReminderDueAsync(DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>
    /// Karar 42: kadrosu açıklanmamış, yöneticileri hatırlatılmamış takım maçları; <paramref name="now"/>'dan sonra ve
    /// <paramref name="until"/>'e kadar başlayacak, hatırlatma anından önce açılmış.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListRosterReminderDueAsync(DateTimeOffset now, DateTimeOffset until, CancellationToken cancellationToken);

    /// <summary>Haftalık soruya henüz cevap vermeyenler. Maç kilitlendikten sonra okunur.</summary>
    Task<IReadOnlyList<Guid>> ListUnansweredAsync(Guid matchId, CancellationToken cancellationToken);
}

/// <param name="LastRoster">Bu maçın kadrosu, katılma sırasıyla.</param>
/// <param name="RosterBefore">Zincirde bir önceki maçın kadrosu; yoksa boş.</param>
/// <param name="Removed">Bu maçta organizatörün kadrodan çıkardıkları.</param>
public sealed record WeeklyPlan(
    Guid OrganizerId, bool VenueIsActive, IReadOnlyList<Guid> LastRoster, IReadOnlyList<Guid> RosterBefore, IReadOnlyList<Guid> Removed);
