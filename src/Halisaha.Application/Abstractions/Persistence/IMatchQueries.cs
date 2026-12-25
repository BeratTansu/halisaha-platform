using Halisaha.Application.Queries.Matches;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Maç okuma sorguları (Dilim 7). Entity yüklemez, doğrudan projeksiyon yapar (Karar 6).</summary>
public interface IMatchQueries
{
    /// <summary>
    /// Tek maç, iptal ya da tamamlanmış olsa da; yoksa <c>null</c>. Tek SQL komutu: saha, ilçe, il, organizatörün adı ve
    /// kadro sayısı aynı sorguda gelir. Kadronun kendisi gelmez (Dilim 8). <paramref name="viewerId"/>'nin bu maçla ilgili
    /// gerçekleri (organizatör mü, kadroda mı, bekleyen isteği, reddedilmiş başvurusu, profili) de aynı komutta (Dilim 13).
    /// </summary>
    Task<MatchSnapshot?> GetAsync(Guid matchId, Guid viewerId, CancellationToken cancellationToken);

    /// <summary>Girişsiz sayfa (Dilim 37): kişi bilgisi seçilmez.</summary>
    Task<PublicMatchRow?> GetPublicAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Maçın kadrosu; maç yoksa <c>null</c>. Organizatör başta, sonra katılma sırasına göre. Herkes "Ad S." (G1, 3 Aralık:
    /// kadroda da tam ad yok) ve pozisyonla; seviye ve e-posta yok. <c>IsMe</c> yalnızca <paramref name="viewerId"/>'nin
    /// satırında doğru. Telefon (Dilim 14, G2) yalnızca <see cref="Halisaha.Domain.Rules.RosterPhones"/>'un koşulları
    /// <paramref name="now"/> anında tutunca; filtre SQL'de. Tek SQL komutu.
    /// </summary>
    Task<MatchRosterResult?> GetRosterAsync(Guid matchId, Guid viewerId, DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>
    /// Kadrodaki herkesin tercih ettiği pozisyon (Dilim 22): maç tamamlanırken sahayı kural kurar, kural pozisyonu ister.
    /// Maç yoksa boş. Tek SQL komutu.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, Domain.Enums.Position>> GetPreferredPositionsAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Maçın bütün kadrosu yoklamasıyla (Dilim 9); maç yoksa <c>null</c>. Organizatör başta, sonra katılma sırasına
    /// göre; herkes "Ad S.". Kime ne gösterileceği (G3) burada değil, handler'da. Tek SQL komutu.
    /// </summary>
    Task<MatchAttendanceSnapshot?> GetAttendanceAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Puan sayfasının ham hâli (Dilim 9): bütün kadro, yoklamasıyla ve <paramref name="raterId"/>'nin her birine bu maçta
    /// verdiği puanla (vermediyse <c>null</c>); maç yoksa <c>null</c>. Başkalarının verdiği puanlar okunmaz (G4).
    /// Tek SQL komutu.
    /// </summary>
    Task<MatchRatingSnapshot?> GetRatingSheetAsync(Guid matchId, Guid raterId, CancellationToken cancellationToken);

    /// <summary>
    /// Katılınabilir maçlar: açık, başlamamış, boş yeri olan, sahası aktif. Filtre, sıralama ve sayfalama SQL'de;
    /// tek SQL komutu. Konumla: yarıçap içindekiler, yakından uzağa. İlçeyle: o ilçenin sahalarındakiler, en erkenden.
    /// Her satırda arayanın o maçla ilgili gerçekleri de gelir (Dilim 13, rozet), aynı komutta.
    /// </summary>
    Task<IReadOnlyList<MatchSearchRow>> SearchAsync(MatchSearchCriteria criteria, CancellationToken cancellationToken);

    /// <summary>
    /// Dilim 34 (gün çipleri): aynı "katılınabilir" tanımıyla, bölgedeki maçlar başlama anına göre sayılmış. Güne çevirmek
    /// uygulamanın işi (saat dilimi SQL'e girmez); satır sayısı farklı başlama anı kadar. Tek SQL komutu.
    /// </summary>
    Task<IReadOnlyList<MatchStartCount>> CountStartsAsync(
        SearchArea area, DateTimeOffset now, DateTimeOffset until, Domain.Enums.Tempo? tempo, CancellationToken cancellationToken);

    /// <summary>
    /// Dilim 34 (yakın ilçeler): ilçenin aktif sahalarının ortalaması; ilçelerin kendi koordinatı yok. Aktif sahası yoksa <c>null</c>.
    /// </summary>
    Task<DistrictCentre?> GetDistrictCentreAsync(int districtId, CancellationToken cancellationToken);

    /// <summary>
    /// Dilim 26 Parti 2 (kadro kartı): <paramref name="participationId"/> bu maçın bir katılımıysa VE <paramref name="actorId"/> da bu
    /// maçın kadrosundaysa katılımın oyuncusu ("Ad S." ile); değilse <c>null</c>. Kadrodaki kişi kimseye Id'siyle verilmez: istemci
    /// katılımı söyler, kimin olduğunu sunucu bulur. Tek SQL komutu.
    /// </summary>
    Task<RosterMate?> FindRosterMateAsync(Guid matchId, Guid participationId, Guid actorId, CancellationToken cancellationToken);
}

/// <summary>Kadro kartının kişisi: oyuncunun Id'si (yalnızca sunucuda) ve "Ad S.".</summary>
public sealed record RosterMate(Guid PlayerId, string DisplayName);
