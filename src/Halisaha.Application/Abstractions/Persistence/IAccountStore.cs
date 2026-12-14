namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Kullanıcının Identity satırındaki kişi verisi (Dilim 17): ad ve soyad. Identity'nin kendi akışları (parola, e-posta,
/// kilit) burada değil, <c>IIdentityService</c>'te. Kaydetmez değil, hemen yazar (tek UPDATE komutu): bir
/// <see cref="IUnitOfWork"/> transaction'ı içinde çağrılırsa o transaction'la birlikte commit ya da rollback olur.
/// </summary>
public interface IAccountStore
{
    /// <summary>Ad ve soyadı tek komutta yazar. Kullanıcı yoksa <c>false</c>.</summary>
    Task<bool> UpdateNameAsync(Guid userId, string firstName, string lastName, CancellationToken cancellationToken);

    /// <summary>
    /// Hesap silme (Dilim 17, K6): kişi verisi temizlenir, satır kalır (Id ve maç geçmişi ona bağlı). Ad "Silinmiş
    /// oyuncu", e-posta tekil ve teslim edilemez bir adres (aynı e-postayla yeniden kayıt açık), telefon ve parola silinir,
    /// hesap kalıcı kilitlenir, güvenlik damgası yenilenir. Organizatörü olduğu maçlardaki +1 adları da silinir (Dilim 17, G5).
    /// Ona gelen bildirimler silinir; aktörü olduğu bildirimler kalır (Dilim 21). Müsaitliği silinir (Dilim 27).
    /// Kullanıcı yoksa <c>false</c>.
    /// </summary>
    Task<bool> AnonymizeAsync(Guid userId, CancellationToken cancellationToken);
}
