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
}
