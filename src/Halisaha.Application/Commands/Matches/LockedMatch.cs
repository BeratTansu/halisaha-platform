using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Commands.Matches;

/// <summary>
/// Maçı değiştiren komutların ortak iskeleti (Karar 10, kilit protokolü): transaction aç → maçı kilitle ve yükle
/// (yoksa 404) → domain kuralı → commit. Ayrılma, iptal ve kapasite yalnızca kuralda ayrılır.
/// </summary>
internal static class LockedMatch
{
    public static Task RunAsync(
        IMatchRepository matches, IUnitOfWork unitOfWork, Guid actorId, Guid matchId, CancellationToken cancellationToken,
        Action<Match> change)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(actorId));
        }

        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var match = await matches.GetForUpdateAsync(matchId, ct) ?? throw MatchQueryErrors.NotFound();
            change(match);
        }, cancellationToken);
    }
}
