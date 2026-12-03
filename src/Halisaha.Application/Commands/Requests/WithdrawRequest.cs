using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Requests;

/// <summary>İsteği gönderen taraf geri çeker (bugün: başvuran oyuncu). Route iki Id'yi birlikte taşır.</summary>
public sealed record WithdrawRequestCommand(Guid ActorId, Guid MatchId, Guid RequestId);

/// <summary>
/// Sıra: kilit + maç (404) → istek bu maçta mı (404) → RequestPolicy.Withdraw: gönderen mi (403
/// <c>request.not_creator</c>) → maç açık ve başlamamış mı (409) → istek bekliyor mu (409).
/// </summary>
public sealed class WithdrawRequestHandler(
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public async Task HandleAsync(WithdrawRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            var match = await matches.GetForUpdateAsync(command.MatchId, ct) ?? throw MatchQueryErrors.NotFound();
            var request = await requests.GetAsync(command.RequestId, command.MatchId, ct) ?? throw MatchRequestErrors.NotFound();

            RequestPolicy.Withdraw(match, request, command.ActorId, timeProvider.GetUtcNow());
        }, cancellationToken);
    }
}
