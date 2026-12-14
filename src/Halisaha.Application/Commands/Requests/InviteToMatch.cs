using FluentValidation;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Requests;

/// <summary>
/// Organizatör bir oyuncuyu davet eder (Dilim 10). İki yol, biri ve yalnızca biri: <c>PlayerId</c> (birlikte oynadıklarım
/// listesinden, karar 1A) ya da <c>PlayerCode</c> (oyuncunun verdiği kod: kodunu veren davet edilmeyi kabul etmiştir).
/// </summary>
/// <remarks><c>Source</c> (Dilim 20): davetin nereden gönderildiği, yalnızca ölçüm için; verilmezse bilinmiyor.</remarks>
public sealed record InviteToMatchCommand(
    Guid ActorId, Guid MatchId, Guid? PlayerId, string? PlayerCode, Halisaha.Domain.Enums.RequestSource? Source = null);

public sealed class InviteToMatchCommandValidator : AbstractValidator<InviteToMatchCommand>
{
    public InviteToMatchCommandValidator()
    {
        RuleFor(c => c)
            .Must(c => c.PlayerId.HasValue != !string.IsNullOrWhiteSpace(c.PlayerCode))
            .WithName("player")
            .WithMessage("Give either playerId or playerCode, not both.");

        RuleFor(c => c.PlayerId).NotEqual(Guid.Empty).When(c => c.PlayerId.HasValue);

        RuleFor(c => c.Source).IsInEnum().When(c => c.Source.HasValue);
    }
}

/// <summary>
/// Sıra: şekil (400) → davet edilecek kişi, kilitten önce (kod: 400 biçim, 404 yok; Id: birlikte oynamadıysan ve arkadaşın
/// değilse 403; Dilim 26: aranızda engel varsa 409 <c>invitation.unavailable</c>
/// <c>invitation.not_teammate</c>; ikisi de bu maça ait değişebilir veri değil) → kilit + maç (404) → çiftin geçmişi ve
/// bekleyen davet sayısı → RequestPolicy.Invite (403 organizatör değil; 409 maç açık değil/başlamış, zaten kadroda,
/// bekleyen istek, daha önce reddedildi, davet sınırı) → ekle. Var olmayan bir Id de 403 alır: Id tahmin eden biri
/// "bu kişi var mı" öğrenemez.
/// </summary>
public sealed class InviteToMatchHandler(
    IValidator<InviteToMatchCommand> validator,
    IUserQueries users,
    ITeammateQueries teammates,
    IFriendQueries friends,
    IMatchRepository matches,
    IMatchRequestRepository requests,
    IUnitOfWork unitOfWork,
    TimeProvider timeProvider)
{
    /// <returns>Yeni davetin Id'si.</returns>
    public async Task<Guid> HandleAsync(InviteToMatchCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(command));
        }

        await validator.ValidateAndThrowAsync(command, cancellationToken);

        var playerId = await ResolvePlayerAsync(command, cancellationToken);

        // Dilim 26 (B4): engel iki yönde de daveti kapatır. Kilitten önce: engel bu maçın verisi değil (eşzamanlı engelle yarışan
        // davet kalabilir; davetli yine reddeder, kabul edilen risk).
        if (playerId != command.ActorId && await friends.IsBlockedAsync(command.ActorId, playerId, cancellationToken))
        {
            throw InvitationErrors.Unavailable();
        }

        var invitationId = Guid.Empty;

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Önce sıraya gir, sonra bak: kilit ilk okuma; geçmiş ve davet sayısı kilitten sonra.
            var match = await matches.GetForUpdateAsync(command.MatchId, ct) ?? throw MatchQueryErrors.NotFound();
            var history = await requests.GetPairHistoryAsync(command.MatchId, playerId, ct);
            var pendingInvitations = await requests.CountPendingInvitationsAsync(command.MatchId, ct);

            var invitation = RequestPolicy.Invite(
                match, command.ActorId, playerId, history, pendingInvitations, timeProvider.GetUtcNow(), command.Source);

            requests.Add(invitation);
            invitationId = invitation.Id;
        }, cancellationToken);

        return invitationId;
    }

    private async Task<Guid> ResolvePlayerAsync(InviteToMatchCommand command, CancellationToken cancellationToken)
    {
        if (command.PlayerId is { } playerId)
        {
            if (playerId != command.ActorId
                && !await teammates.PlayedTogetherAsync(command.ActorId, playerId, cancellationToken)
                && !await friends.AreFriendsAsync(command.ActorId, playerId, cancellationToken))
            {
                throw InvitationErrors.NotTeammate();
            }

            // Parti 2: arkadaşlık askıda da kalır (D3); askıdaki arkadaş Id'siyle davet edilemez (kodla aramada zaten bulunmaz).
            if (playerId != command.ActorId && !await users.HasPlayerProfileAsync(playerId, cancellationToken))
            {
                throw PlayerErrors.NotFound();
            }

            return playerId;
        }

        if (!PlayerCodes.TryNormalize(command.PlayerCode, out var code))
        {
            throw PlayerErrors.InvalidCode();
        }

        var player = await users.FindPlayerByCodeAsync(code, cancellationToken) ?? throw PlayerErrors.NotFound();
        return player.PlayerId;
    }
}
