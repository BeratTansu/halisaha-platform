using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Match aggregate'ini yazmak için (Karar 10). Kaydetmez: SaveChanges ve commit <see cref="IUnitOfWork"/>'ün işidir.
/// </summary>
public interface IMatchRepository
{
    /// <summary>Maçı organizatörün katılım kaydıyla birlikte ekler. Yeni maç kilit gerektirmez: henüz kimse onu göremez.</summary>
    void Add(Match match);

    /// <summary>
    /// Maç satırını kilitler (<c>FOR NO KEY UPDATE</c>), sonra maçı kadrosuyla birlikte izlenen hâliyle yükler; yoksa
    /// <c>null</c>. Aynı maçı değiştirmek isteyen ikinci komut, birincinin transaction'ı bitene kadar burada bekler ve
    /// sonra kadroyu taze okur (Karar 10, kilit protokolü).
    /// </summary>
    /// <remarks>
    /// <see cref="IUnitOfWork.ExecuteInTransactionAsync"/> içinde ve işin İLK okuması olarak çağrılır: transaction yoksa
    /// kilit hemen bırakılırdı, change tracker doluysa kilitten önce bayat veri okunmuş demektir. İkisi de
    /// <see cref="InvalidOperationException"/>.
    /// </remarks>
    Task<Match?> GetForUpdateAsync(Guid matchId, CancellationToken cancellationToken);

    /// <summary>
    /// Birden çok maçı kilitler ve kadrolarıyla yükler (Dilim 17, hesap silme). Kilitler tek komutta, Id sırasıyla
    /// alınır: aynı maçları başka sırayla kilitleyen iki komut birbirini sonsuza dek beklemez (deadlock). Bulunamayan
    /// Id'ler listede yoktur. <see cref="GetForUpdateAsync"/> ile aynı kurallar: transaction içinde ve ilk okuma.
    /// </summary>
    Task<IReadOnlyList<Match>> GetManyForUpdateAsync(IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken);

    /// <summary>
    /// Maçı kadrosuyla, KİLİTSİZ ve izlenmeyen hâliyle yükler; yoksa <c>null</c>. Yalnızca maçı değiştirmeyen ve bayat
    /// okumanın sonradan düzeltildiği komutlar için: puanlama (Karar 10, kilit tablosu). Puan yazılırken yoklama
    /// değişirse puan durur ama istatistik onu güncel yoklamayla filtreler.
    /// </summary>
    Task<Match?> GetWithRosterAsync(Guid matchId, CancellationToken cancellationToken);
}
