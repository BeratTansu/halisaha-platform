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
}
