using Halisaha.Application.Queries.GetMe;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>Kullanıcı okuma sorguları: <c>GET /api/me</c>, oyuncu profili var mı ve profil ilçesi (Dilim 7).</summary>
public interface IUserQueries
{
    /// <summary>
    /// Kullanıcıyı, varsa oyuncu profilini, ilçe ve il adlarıyla birlikte tek SQL komutunda getirir.
    /// Kullanıcı yoksa <c>null</c>.
    /// </summary>
    Task<MeResult?> GetMeAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Kullanıcının etkin oyuncu profili var mı (Dilim 26 Parti 2: silinmemiş ve askıda değil). Karar 2: oyuncu olmanın göstergesi
    /// rol değil profildir; maç açmak gibi profil gerektiren işlemler bunu sorar (admin'in profili yoktur).
    /// </summary>
    Task<bool> HasPlayerProfileAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Dilim 37: oyuncu pozisyonunu henüz seçmedi mi (kısa kayıt). Kadroya sokan her komut sorar. Profil yoksa <c>false</c>.</summary>
    Task<bool> NeedsPositionAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Dilim 26 Parti 2: kullanıcının profili askıda mı. Giriş (parola doğruysa 403), yenileme (401) ve parola sıfırlama (mail yok)
    /// sorar. Profili olmayan (admin) askıda değildir.
    /// </summary>
    Task<bool> IsSuspendedAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>Oyuncu profilindeki tercih edilen ilçe; profil yoksa <c>null</c>. Maç aramasının varsayılan bölgesi.</summary>
    Task<int?> GetPreferredDistrictIdAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Profil soruları (Dilim 22): hatlar, seviye, son cevaplama anı ve ham cevaplar, tek SQL komutunda. Profil yoksa ya da hesap
    /// silinmişse <c>null</c>.
    /// </summary>
    Task<Halisaha.Application.Queries.Me.AssessmentSnapshot?> GetAssessmentAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Oyuncu kodu tam eşleşen oyuncu, "Ad S." ve pozisyonla; yoksa <c>null</c> (Dilim 10). Kod saklanan biçimde gelir
    /// (normalize edilmiş). Benzersiz index'le tek satır; liste dönmez, önek araması yok.
    /// </summary>
    Task<Halisaha.Application.Queries.Players.PlayerLookupResult?> FindPlayerByCodeAsync(string code, CancellationToken cancellationToken);
}
