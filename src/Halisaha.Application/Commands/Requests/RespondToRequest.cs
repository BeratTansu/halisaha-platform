using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Requests;

/// <summary>İsteğe alan taraf cevap verir (bugün: organizatör, başvuruya). Route iki Id'yi birlikte taşır.</summary>
public sealed record RespondToRequestCommand(Guid ActorId, Guid MatchId, Guid RequestId);

/// <summary>
/// Kabul: oyuncu kadroya girer ve istek Accepted olur, ikisi ya birlikte ya hiç. Sıra: kilit + maç (404) → istek bu
/// maçta mı (404) → RequestPolicy.Accept: alan taraf mı (403) → açık ve başlamamış mı (409) → bekliyor mu (409) →
/// kadroya ekle (dolu: 409 <c>match.full</c>, istek Pending kalır).
/// </summary>
/// <remarks>
/// Son boş yere aynı anda iki kabul: ikincisi kilitte bekler, sonra kadroyu taze okur ve <c>match.full</c> alır.
/// Kilit olmasaydı ikisi de "1 yer var" görür, kadro kapasiteyi aşardı (MatchConcurrencyTests).
/// </remarks>
public sealed class AcceptRequestHandler(
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider,
    IUserQueries users)
{
    public async Task HandleAsync(RespondToRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        // Dilim 37: daveti kabul eden kadroya girer, pozisyonu belli olmalı. Başvuruyu kabul eden organizatörünki zaten belli.
        if (await users.NeedsPositionAsync(command.ActorId, cancellationToken))
        {
            throw ProfileErrors.PositionRequired();
        }

        await RequestResponse.RunAsync(matches, requests, unitOfWork, command, cancellationToken,
            (match, request) => RequestPolicy.Accept(match, request, command.ActorId, timeProvider.GetUtcNow()));
    }
}

/// <summary>Ret: istek Rejected olur; dolu maç reddi engellemez. Aynı yönde tekrar istek gönderilemez (Karar 9).</summary>
public sealed class RejectRequestHandler(
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    public Task HandleAsync(RespondToRequestCommand command, CancellationToken cancellationToken) =>
        RequestResponse.RunAsync(matches, requests, unitOfWork, command, cancellationToken,
            (match, request) => RequestPolicy.Reject(match, request, command.ActorId, timeProvider.GetUtcNow()));
}

/// <summary>Kabul ve reddin ortak iskeleti: kilit, yükleme ve 404'ler bir kez yazılır, yalnızca kural farklı.</summary>
internal static class RequestResponse
{
    public static async Task RunAsync(
        IMatchRepository matches,
        IMatchRequestRepository requests,
        IUnitOfWork unitOfWork,
        RespondToRequestCommand command,
        CancellationToken cancellationToken,
        Action<Domain.Entities.Match, Domain.Entities.MatchRequest> respond)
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

            respond(match, request);
        }, cancellationToken);
    }
}
