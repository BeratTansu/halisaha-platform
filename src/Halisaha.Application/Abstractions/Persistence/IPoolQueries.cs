using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Havuzdaki bir oyuncu (Dilim 27): müsaitliği (salt okunur kopya), kısa adı ("Ahmet Y.") ve bekleyen davet sayısı.</summary>
public sealed record PoolPlayerRow(PlayerAvailability Availability, string DisplayName, int PendingInvitations)
{
    public Guid PlayerId => Availability.UserId;
}

/// <summary>Bir ildeki katılınabilir maç ve organizatörü.</summary>
public sealed record PoolMatchRow(SuggestionMatchRow Match, Guid OrganizerId);

/// <summary>
/// Bir ilin havuzunu hesaplamak için gereken her şey (Dilim 27). Hiçbiri saklanmış bir "havuz" değil: müsaitlik satırları, kadrolar,
/// istekler, arkadaşlık ve engeller o an okunur. Çiftler (organizatör, oyuncu) ya da (maç, oyuncu).
/// </summary>
/// <param name="Busy">Oyuncunun kadrosunda olduğu, iptal edilmemiş maçların başlama anları (D10: o gün o dilimde meşgul).</param>
/// <param name="Related">(maç, oyuncu): kadroda, bekleyen isteği ya da reddettiği daveti var.</param>
/// <param name="Blocked">(organizatör, oyuncu): iki yönden biri engellemiş.</param>
/// <param name="Known">(organizatör, oyuncu): arkadaş ya da birlikte oynamışlar.</param>
/// <param name="PoolInvited">(organizatör, oyuncu): son 24 saatte bu organizatörün maçından havuz daveti.</param>
/// <param name="PoolRejected">(organizatör, oyuncu): son 7 günde bu organizatörün havuz davetini reddetmiş.</param>
public sealed record PoolFacts(
    IReadOnlyList<PoolPlayerRow> Players,
    IReadOnlyList<PoolMatchRow> Matches,
    IReadOnlyDictionary<Guid, IReadOnlyList<DateTimeOffset>> Busy,
    IReadOnlySet<(Guid MatchId, Guid PlayerId)> Related,
    IReadOnlySet<(Guid OrganizerId, Guid PlayerId)> Blocked,
    IReadOnlySet<(Guid OrganizerId, Guid PlayerId)> Known,
    IReadOnlySet<(Guid OrganizerId, Guid PlayerId)> PoolInvited,
    IReadOnlySet<(Guid OrganizerId, Guid PlayerId)> PoolRejected);

/// <summary>Havuz sorguları (Dilim 27). Projeksiyon; her parça tek SQL komutu.</summary>
public interface IPoolQueries
{
    /// <summary>
    /// İlin havuzu: müsaitliği süresi dolmamış, etkin profilli, ilçelerinden biri bu ilde olan oyuncular; ilin katılınabilir maçları
    /// (aramadaki tanım: açık, başlamamış, boş yeri var, sahası aktif). <paramref name="onlyPlayerId"/> verilirse yalnızca o oyuncu
    /// (havuz davetinin denetimi). Maç sayısı en çok <paramref name="maxMatches"/>, en erkenden.
    /// </summary>
    Task<PoolFacts> GetAsync(int provinceId, DateTimeOffset now, int maxMatches, Guid? onlyPlayerId, CancellationToken cancellationToken);

    /// <summary>Oyuncuların kadrosunda oldukları, iptal edilmemiş ve <paramref name="startingFrom"/>'dan sonra başlayan maçların başlama anları.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<DateTimeOffset>>> ListBusyAsync(
        IReadOnlyCollection<Guid> playerIds, DateTimeOffset startingFrom, CancellationToken cancellationToken);
}
