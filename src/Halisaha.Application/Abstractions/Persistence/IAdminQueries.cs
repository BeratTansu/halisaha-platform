using Halisaha.Application.Queries.Admin;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Yönetici panelinin okuma sorguları (Dilim 36a, 36b). Üyenin adı geçer; telefonu, e-postası ve özel mesajı bu port'tan geçmez.
/// </summary>
public interface IAdminQueries
{
    /// <param name="now">Şimdi.</param>
    /// <param name="firstWeek">Grafiğin ilk haftasının başı (Pazartesi 00:00, Türkiye).</param>
    /// <param name="cancellationToken">İptal.</param>
    Task<AdminOverviewResult> GetOverviewAsync(DateTimeOffset now, DateTimeOffset firstWeek, CancellationToken cancellationToken);

    Task<int> CountOpenReportsAsync(CancellationToken cancellationToken);

    Task<AdminVenuePage> ListVenuesAsync(AdminVenueFilter filter, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>Tek saha, kapalı olsa da. Yoksa <c>null</c>.</summary>
    Task<AdminVenueResult?> GetVenueAsync(int venueId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<AdminMemberPage> ListMembersAsync(AdminMemberFilter filter, CancellationToken cancellationToken);

    /// <summary>Tek üye; silinmiş ya da oyuncu profili yoksa <c>null</c>.</summary>
    Task<AdminMemberDetail?> GetMemberAsync(Guid userId, DateTimeOffset now, CancellationToken cancellationToken);

    Task<AdminMatchPage> ListMatchesAsync(AdminMatchFilter filter, DateTimeOffset now, CancellationToken cancellationToken);

    Task<AdminMatchDetail?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken);
}
