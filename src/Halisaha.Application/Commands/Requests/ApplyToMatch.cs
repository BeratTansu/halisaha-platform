using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Requests;

/// <summary>
/// Oyuncu maça başvurur. Başvuran <see cref="ActorId"/>'dir (token'dan); gövdede alan yok. <see cref="Source"/> (Dilim 20):
/// başvurunun nereden geldiği, yalnızca ölçüm için; verilmezse bilinmiyor.
/// </summary>
public sealed record ApplyToMatchCommand(Guid ActorId, Guid MatchId, Halisaha.Domain.Enums.RequestSource? Source = null);

/// <summary>
/// Sıra: kim (profil, 403) → kilit + maç (404) → çiftin geçmişi → RequestPolicy.Apply (409'lar) → ekle. Dolu maça
/// başvurulabilir (Dilim 8 kararı A): başvuru bekler, yer açılınca organizatör kabul eder.
/// </summary>
public sealed class ApplyToMatchHandler(
    IUserQueries users,
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <returns>Yeni başvurunun Id'si.</returns>
    public async Task<Guid> HandleAsync(ApplyToMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        // Kim: profil değişebilir veri değil (bu maça ait değil), kilitten önce sorulabilir (Karar 10, sıra kuralı).
        if (!await users.HasPlayerProfileAsync(command.ActorId, cancellationToken))
        {
            throw MatchCreationErrors.PlayerProfileRequired();
        }

        if (await users.NeedsPositionAsync(command.ActorId, cancellationToken))
        {
            throw ProfileErrors.PositionRequired();
        }

        var requestId = Guid.Empty;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Önce sıraya gir, sonra bak: kilit ilk okuma.
            var match = await matches.GetForUpdateAsync(command.MatchId, ct) ?? throw MatchQueryErrors.NotFound();
            var history = await requests.GetPairHistoryAsync(command.MatchId, command.ActorId, ct);

            var request = RequestPolicy.Apply(match, command.ActorId, history, timeProvider.GetUtcNow(), command.Source);

            requests.Add(request);
            requestId = request.Id;
        }, cancellationToken);

        return requestId;
    }
}
