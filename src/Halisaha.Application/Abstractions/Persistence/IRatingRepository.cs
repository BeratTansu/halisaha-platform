using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// Puanlar (Karar 10). Puan değişmez ve silinmez: güncelleme ya da silme metodu yok. Kaydetmez: SaveChanges ve commit
/// <see cref="IUnitOfWork"/>'ün işidir.
/// </summary>
public interface IRatingRepository
{
    /// <summary>
    /// Bu puanlayanın bu maçta verdiği bütün puanlar: <c>RatingPolicy</c>'nin "bu kişiye zaten puan verdi mi" sorusu.
    /// Yalnızca okunur, izlenmez.
    /// </summary>
    Task<IReadOnlyList<Rating>> GetRaterHistoryAsync(Guid matchId, Guid raterId, CancellationToken cancellationToken);

    void Add(Rating rating);
}
