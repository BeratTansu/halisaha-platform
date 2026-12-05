using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Matches;

/// <summary>Organizatör bir oyuncuyu kadrodan çıkarır (Dilim 16). Oyuncu route'tan (organizatöre kadroda Id'si döner), organizatör token'dan.</summary>
public sealed record RemoveFromRosterCommand(Guid ActorId, Guid MatchId, Guid PlayerId);

/// <summary>
/// Sıra: kilit + maç (404) → çiftin kabul edilmiş isteği → RequestPolicy.RemoveFromRoster (403, 409 başlamış / açık değil /
/// kendisi, 404 kadroda değil). Yer boşalır, maç yeniden aramada görünür; oyuncu bu maça yeniden başvuramaz (karar D2).
/// Kilit: aynı anda gelen bir kabul ya da ayrılma aynı kadroyu değiştiremez.
/// </summary>
public sealed class RemoveFromRosterHandler(
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public Task HandleAsync(RemoveFromRosterCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        return unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var match = await matches.GetForUpdateAsync(command.MatchId, ct) ?? throw MatchQueryErrors.NotFound();

            // Kadroya bir istekle girdiyse o istek "çıkarıldı" olur. Geçmiş izlenmeden okunur; değişecek olan izlenerek yüklenir.
            var history = await requests.GetPairHistoryAsync(command.MatchId, command.PlayerId, ct);
            var acceptedId = history
                .Where(r => r.Status == RequestStatus.Accepted)
                .OrderByDescending(r => r.ClosedAt)
                .Select(r => (Guid?)r.Id)
                .FirstOrDefault();
            var accepted = acceptedId is { } id ? await requests.GetAsync(id, command.MatchId, ct) : null;

            RequestPolicy.RemoveFromRoster(match, accepted, command.ActorId, command.PlayerId, timeProvider.GetUtcNow());
        }, cancellationToken);
    }
}
