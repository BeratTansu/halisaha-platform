using Halisaha.Application.Queries.Admin;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Yönetici panelinin okuma sorguları (Dilim 36a). Yalnızca sayı ve saha döner: oyuncunun adı, telefonu ve mesajı bu port'tan geçmez.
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
}
