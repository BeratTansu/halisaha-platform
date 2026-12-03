namespace Halisaha.Application.Abstractions.Identity;

/// <summary>
/// Oturumların (refresh token aileleri) deposu (Dilim 11, Karar 11 L1). Bir oturum girişte başlar; her yenileme
/// sunulan token'ı tüketir ve aynı aileden yenisini verir; ailenin bitiş anı başta bellidir ve kaymaz. Tüketilmiş bir
/// token tekrar gelirse aile iptal edilir. Veritabanında yalnızca token'ın özeti durur.
/// Üç metot da bir <c>IUnitOfWork</c> transaction'ı içinde çağrılmalıdır; dışında çağrılırsa exception fırlatır
/// (yazmalar sessizce kaybolmasın, kilit hemen bırakılmasın).
/// </summary>
public interface IRefreshTokenStore
{
    /// <summary>
    /// Kullanıcı için yeni bir oturum ailesi ve ilk token'ını unit of work'e ekler; kaydetme ve commit çağıranındır.
    /// Önce kullanıcının süresi dolmuş ya da iptal edilmiş eski ailelerini siler (tablo sınırsız büyümesin).
    /// </summary>
    Task<IssuedRefreshToken> StartSessionAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Token'ın ailesini kilitler, sonra kuralı uygular. Aynı aileye aynı anda gelen iki yenileme sıraya girer:
    /// ikincisi birincinin tükettiği token'ı görür ve <see cref="RefreshTokenRotationStatus.Reused"/> alır.
    /// Unit of work'ün ilk okuması olmalıdır. Reddedilen sonuç da commit edilmelidir: tekrar kullanımda ailenin
    /// iptali bu transaction'ın yazmasıdır; çağıran hata fırlatmayı commit'ten sonraya bırakır.
    /// </summary>
    Task<RefreshTokenRotation> RotateAsync(string token, CancellationToken cancellationToken);

    /// <summary>
    /// Çıkış: token'ın ailesini iptal eder. Token bilinmiyorsa, ailenin süresi dolmuşsa ya da aile zaten iptalse
    /// hiçbir şey yapmaz (çıkış her zaman başarılıdır). Unit of work'ün ilk okuması olmalıdır.
    /// </summary>
    Task EndSessionAsync(string token, CancellationToken cancellationToken);
}
