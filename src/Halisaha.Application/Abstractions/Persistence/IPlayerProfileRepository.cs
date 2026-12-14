using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// PlayerProfile aggregate'inin kaydı: Register'da <see cref="Add"/>, profil düzenlemede <see cref="GetAsync"/> (Dilim 17).
/// Kaydetmez; değişiklikleri <see cref="IUnitOfWork"/> kaydeder ve commit eder.
/// </summary>
public interface IPlayerProfileRepository
{
    void Add(PlayerProfile profile);

    /// <summary>Profili izlenen hâliyle yükler (değişiklikleri UoW kaydeder); yoksa <c>null</c>.</summary>
    Task<PlayerProfile?> GetAsync(Guid userId, CancellationToken cancellationToken);

    /// <summary>
    /// Dilim 26 Parti 2: profil satırını kilitler (FOR NO KEY UPDATE, arkadaşlık komutlarının çift kilidiyle aynı kilit) ve durumunu
    /// döner. Transaction içinde ve ilk okuma olarak çağrılmalı. Kilit sırası her yerde aynı: önce profil, sonra maçlar (askıya alma,
    /// hesap silme ve engel aynı sırayla kilitler; karşılıklı bekleme olmaz).
    /// </summary>
    Task<ProfileLockState> LockAsync(Guid userId, CancellationToken cancellationToken);
}

/// <summary>Kilitlenen profilin durumu: yok (admin ya da böyle bir kullanıcı yok), etkin, silinmiş, askıda.</summary>
public enum ProfileLockState { Missing = 0, Active = 1, Deleted = 2, Suspended = 3 }
