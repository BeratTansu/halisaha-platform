using Halisaha.Domain.Entities;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>
/// MVP oyları (Dilim 22). Oy değişmez: güncelleme yok; yalnızca oy verenin hesabı silinince gider (AccountStore). Kaydetmez:
/// SaveChanges ve commit <see cref="IUnitOfWork"/>'ün işidir.
/// </summary>
public interface IMvpVoteRepository
{
    /// <summary>Bu maçın bütün oyları (sonucu hesaplamak ve \"zaten oy verdi mi\" için). Yalnızca okunur, izlenmez.</summary>
    Task<IReadOnlyList<MvpVote>> GetForMatchAsync(Guid matchId, CancellationToken cancellationToken);

    void Add(MvpVote vote);

    /// <summary>
    /// Sonucu açıklanacak maçlar: tamamlanmış, <paramref name="completedBefore"/>'dan önce, henüz açıklanmamış ve en az bir oyu
    /// olan (oysuz maçta açıklanacak bir şey yok, satıra hiç dokunulmaz).
    /// </summary>
    Task<IReadOnlyList<Guid>> GetMatchesDueForRevealAsync(DateTimeOffset completedBefore, CancellationToken cancellationToken);
}
