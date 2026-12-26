using Halisaha.Domain.Enums;
using MatchType = Halisaha.Domain.Enums.MatchType;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Önerinin oyuncu tarafının ham hâli (Dilim 20): profilin ilçesi/ili, pozisyonu, seviyesi ve son oynadığı maçların başlama
/// saatleri (tamamlanmış, "geldi"). Saat alışkanlığı bunlardan hesaplanır, saklanmaz. Dilim 27: <paramref name="RecentLines"/>
/// son oynanan maçlarda gerçekten oynadığı hatlar (oynanan kadro fotoğrafı), en yeniden; oynadığı hat bunlardan hesaplanır.
/// </summary>
public sealed record SuggestionPlayerRow(
    Guid PlayerId,
    int DistrictId,
    int ProvinceId,
    Position Position,
    int SkillLevel,
    IReadOnlyList<DateTimeOffset> RecentStarts,
    IReadOnlyList<Position> RecentLines);

/// <summary>
/// Önerinin maç tarafının ham hâli: kim kadroda (Id'ler, güç ve tanıdık hesabı için), saha ve ilçesi/ili. Eksik oyuncu domain
/// formülüyle hesaplanır. Dilim 27: kaleci var mı yerine hat açığının girdileri: organizatörün dizilişleri ve kadronun (üyeler ve
/// +1'ler) hatları; açık domain'de (<see cref="Domain.Rules.LineGaps"/>).
/// </summary>
public sealed record SuggestionMatchRow(
    Guid Id,
    MatchType Type,
    DateTimeOffset StartsAt,
    int Capacity,
    int ExternalPlayerCount,
    IReadOnlyList<Guid> RosterIds,
    Domain.Rules.Formation? FormationA,
    Domain.Rules.Formation? FormationB,
    IReadOnlyList<Position> RosterLines,
    int VenueId,
    string VenueName,
    int DistrictId,
    string DistrictName,
    int ProvinceId)
{
    public int? PricePerPlayer { get; init; }

    /// <summary>Karar 42: kartta görünür, öneriyi etkilemez.</summary>
    public Halisaha.Domain.Enums.Tempo? Tempo { get; init; }
    public Halisaha.Application.Queries.Squads.SquadBadge? Squad { get; init; }

    /// <summary>Dilim 35: haftalık kadro için tutulan yer; yalnızca oyuncuya önerilen maçlarda dolu (organizatör kendi maçında hepsini görür).</summary>
    public int HeldSpots { get; init; }
}

/// <summary>Öneri sorguları (Dilim 20). Entity yüklemez, projeksiyon yapar; her metot tek SQL komutu.</summary>
public interface ISuggestionQueries
{
    /// <summary>
    /// Verilen oyuncuların öneri bilgisi; profili olmayan ya da silinmiş olan listede yoktur. Her oyuncunun en yeni
    /// <paramref name="recentMatches"/> maçı.
    /// </summary>
    Task<IReadOnlyList<SuggestionPlayerRow>> GetPlayersAsync(
        IReadOnlyCollection<Guid> playerIds, int recentMatches, CancellationToken cancellationToken);

    /// <summary>
    /// Oyuncuya önerilebilecek maçlar: aramadaki "katılınabilir" tanımı (açık, başlamamış, boş yeri var, sahası aktif), il
    /// <paramref name="provinceId"/>, ve oyuncunun hiçbir ilişkisi yok: organizatörü değil, kadroda değil, bu maçta hiçbir
    /// isteği yok (bekleyen, reddedilen, geri çekilen, çıkarıldığı). En erkenden, en fazla <paramref name="take"/>.
    /// </summary>
    Task<IReadOnlyList<SuggestionMatchRow>> ListCandidatesAsync(
        Guid playerId, int provinceId, DateTimeOffset now, int take, CancellationToken cancellationToken);

    /// <summary>Tek maçın öneri bilgisi, durumundan bağımsız; yoksa <c>null</c>. Davet önerisinin maç tarafı.</summary>
    Task<SuggestionMatchRow?> GetMatchAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Bu maça şu an davet edilemeyecek oyuncular, kadro dışında: bekleyen bir isteği olan (başvuru ya da davet) ve daha önce
    /// daveti reddetmiş olan (<see cref="Domain.Rules.RequestPolicy"/>'nin 409'ları). Kadrodan çıkarılan ve başvurusu reddedilen
    /// davet edilebilir (Dilim 16, D2), listede yoktur.
    /// </summary>
    Task<IReadOnlySet<Guid>> ListUninvitableAsync(Guid matchId, CancellationToken cancellationToken);
}
