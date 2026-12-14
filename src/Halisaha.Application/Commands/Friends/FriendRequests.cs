using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Friends;

/// <summary>Ortak adımlar: çifti kilitle, gönderenin ve alıcının profili var mı bak, durumu oku.</summary>
internal static class FriendLocks
{
    /// <summary>
    /// Çifti kilitler. Kendi profili olmayan (admin, silinmiş) 403 <c>profile.required</c>; karşı taraf yoksa
    /// <paramref name="missingOther"/>.
    /// </summary>
    public static async Task LockPairAsync(
        IFriendRepository repository, Guid actorId, Guid otherId, Func<Exception> missingOther, CancellationToken cancellationToken)
    {
        var locked = await repository.LockPlayersAsync([actorId, otherId], cancellationToken);
        if (!locked.Contains(actorId))
        {
            throw ProfileErrors.Required();
        }

        if (!locked.Contains(otherId))
        {
            throw missingOther();
        }
    }
}

/// <summary>Sonuç: istek gönderildi ya da karşı taraf zaten istemişti, arkadaş oldunuz.</summary>
public sealed record SendFriendRequestResult(Guid? RequestId, Guid PlayerId, string DisplayName, bool BecameFriends);

/// <summary>Oyuncu koduyla arkadaşlık isteği (A1). Kod "HS-7K2Q-9MXA", "7k2q9mxa" ya da "#7K2Q9MXA" biçiminde yazılabilir.</summary>
public sealed record SendFriendRequestCommand(Guid ActorId, string? Code);

/// <summary>
/// Sıra: kod biçimi (400) → kodun sahibi (404 <c>player.not_found</c>; kendisi 400 <c>friend.self</c>) → çift kilidi (profilin yoksa
/// 403) → FriendshipPolicy.Send (engel ya da 30 gün 409 <c>friend.request_unavailable</c>, arkadaş 409, açık istek 409, saatlik 429,
/// 500 sınırı 409) → yaz.
/// </summary>
public sealed class SendFriendRequestHandler(
    IUserQueries users, IFriendRepository friends, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task<SendFriendRequestResult> HandleAsync(SendFriendRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!PlayerCodes.TryNormalize(command.Code, out var code))
        {
            throw PlayerErrors.InvalidCode();
        }

        var player = await users.FindPlayerByCodeAsync(code, cancellationToken) ?? throw PlayerErrors.NotFound();
        return await SendToAsync(command.ActorId, player.PlayerId, player.DisplayName, PlayerErrors.NotFound, cancellationToken);
    }

    /// <summary>
    /// Kod ve kadro kartı (Parti 2) ortak yolu: kendin (400) → çift kilidi (profilin yoksa 403, karşı taraf etkin değilse
    /// <paramref name="missingOther"/>) → FriendshipPolicy.Send → yaz.
    /// </summary>
    internal async Task<SendFriendRequestResult> SendToAsync(
        Guid actorId, Guid playerId, string displayName, Func<Exception> missingOther, CancellationToken cancellationToken)
    {
        if (playerId == actorId)
        {
            throw FriendErrors.Self();
        }

        SendFriendRequestResult? result = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await FriendLocks.LockPairAsync(friends, actorId, playerId, missingOther, ct);
            var now = timeProvider.GetUtcNow();
            var pair = await friends.GetPairAsync(actorId, playerId, ct);
            var outcome = FriendshipPolicy.Send(
                actorId, playerId, pair,
                await friends.CountFriendsAsync(actorId, ct),
                await friends.CountFriendsAsync(playerId, ct),
                await friends.CountRequestsSentSinceAsync(actorId, now.AddHours(-1), ct),
                now);

            foreach (var removed in outcome.Removed)
            {
                friends.Remove(removed);
            }

            if (outcome.Created is { } created)
            {
                friends.Add(created);
            }

            if (outcome.Friendship is { } friendship)
            {
                friends.Add(friendship);
            }

            result = new SendFriendRequestResult(outcome.Created?.Id, playerId, displayName, outcome.Friendship is not null);
        }, cancellationToken);

        return result!;
    }
}

/// <summary>Kadro kartından arkadaşlık isteği (Dilim 26 Parti 2, V3 B): kişi Id'siyle değil, bu maçtaki katılımıyla.</summary>
public sealed record SendFriendRequestToParticipantCommand(Guid ActorId, Guid MatchId, Guid ParticipationId);

/// <summary>
/// Sıra: katılımın oyuncusu (bu maçta yoksa ya da sen kadroda değilsen 404 <c>participant.not_found</c>) → kodla istekteki yol
/// (kendin 400, profilin yoksa 403, karşı taraf artık etkin değilse 404, engel ya da 30 gün 409 "gönderilemedi", arkadaş 409, açık
/// istek 409, saatte 20 429, 500 sınırı 409). Karşı taraf sana zaten istemişse arkadaş olursunuz.
/// </summary>
public sealed class SendFriendRequestToParticipantHandler(IMatchQueries matches, SendFriendRequestHandler send)
{
    public async Task<SendFriendRequestResult> HandleAsync(SendFriendRequestToParticipantCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var mate = await matches.FindRosterMateAsync(command.MatchId, command.ParticipationId, command.ActorId, cancellationToken)
            ?? throw RosterErrors.ParticipantNotFound();
        return await send.SendToAsync(command.ActorId, mate.PlayerId, mate.DisplayName, RosterErrors.ParticipantNotFound, cancellationToken);
    }
}

/// <summary>İsteği alan kabul eder ya da reddeder. Ret sessiz (B3).</summary>
public sealed record RespondToFriendRequestCommand(Guid ActorId, Guid RequestId, bool Accept);

/// <summary>
/// Sıra: isteğin çifti (yoksa 404) → çift kilidi → isteği yeniden oku (bu arada geri çekilmiş olabilir: 404) → FriendshipPolicy
/// (alan sen değilsen ya da kapalıysa 404, sınır 409) → kabulde arkadaşlık + çiftin bütün açık istekleri silinir.
/// </summary>
public sealed class RespondToFriendRequestHandler(
    IFriendQueries queries, IFriendRepository friends, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task HandleAsync(RespondToFriendRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var pairIds = await queries.GetRequestPairAsync(command.RequestId, cancellationToken);
        if (pairIds is not { } ids || ids.RecipientId != command.ActorId)
        {
            throw FriendErrors.RequestNotFound();
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await FriendLocks.LockPairAsync(friends, command.ActorId, ids.SenderId, FriendErrors.RequestNotFound, ct);
            var now = timeProvider.GetUtcNow();
            var pair = await friends.GetPairAsync(ids.SenderId, command.ActorId, ct);
            var request = pair.Requests.FirstOrDefault(r => r.Id == command.RequestId) ?? throw FriendErrors.RequestNotFound();

            if (!command.Accept)
            {
                FriendshipPolicy.Reject(request, command.ActorId, now);
                return;
            }

            var friendship = FriendshipPolicy.Accept(
                request, command.ActorId, pair,
                await friends.CountFriendsAsync(command.ActorId, ct),
                await friends.CountFriendsAsync(ids.SenderId, ct),
                now);
            friends.Add(friendship);
            foreach (var row in pair.Requests.Where(r => r.Status == Domain.Enums.FriendRequestStatus.Pending))
            {
                friends.Remove(row);
            }
        }, cancellationToken);
    }
}

/// <summary>Gönderen açık isteğini geri çeker; satır silinir.</summary>
public sealed record WithdrawFriendRequestCommand(Guid ActorId, Guid RequestId);

public sealed class WithdrawFriendRequestHandler(
    IFriendQueries queries, IFriendRepository friends, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task HandleAsync(WithdrawFriendRequestCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        var pairIds = await queries.GetRequestPairAsync(command.RequestId, cancellationToken);
        if (pairIds is not { } ids || ids.SenderId != command.ActorId)
        {
            throw FriendErrors.RequestNotFound();
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await FriendLocks.LockPairAsync(friends, command.ActorId, ids.RecipientId, FriendErrors.RequestNotFound, ct);
            var pair = await friends.GetPairAsync(command.ActorId, ids.RecipientId, ct);
            var request = pair.Requests.FirstOrDefault(r => r.Id == command.RequestId) ?? throw FriendErrors.RequestNotFound();
            FriendshipPolicy.EnsureCanWithdraw(request, command.ActorId, timeProvider.GetUtcNow());
            friends.Remove(request);
        }, cancellationToken);
    }
}

/// <summary>Arkadaşlıktan çıkar. Karşı tarafa söylenmez (B3); arkadaş değilse 404.</summary>
public sealed record RemoveFriendCommand(Guid ActorId, Guid FriendId);

public sealed class RemoveFriendHandler(IFriendRepository friends, IUnitOfWork unitOfWork)
{
    public async Task HandleAsync(RemoveFriendCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.FriendId == command.ActorId)
        {
            throw FriendErrors.NotFriend();
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            // Silinmiş arkadaş zaten yok (hesap silme satırı sildi); kilit bulunamazsa da 404.
            await FriendLocks.LockPairAsync(friends, command.ActorId, command.FriendId, FriendErrors.NotFriend, ct);
            var pair = await friends.GetPairAsync(command.ActorId, command.FriendId, ct);
            friends.Remove(pair.Friendship ?? throw FriendErrors.NotFriend());
        }, cancellationToken);
    }
}
