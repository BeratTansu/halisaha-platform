using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Friends;

public sealed record BlockPlayerCommand(Guid ActorId, Guid PlayerId);

/// <summary>
/// Engelle (A7, B4). Sıra: kendin (400 <c>block.self</c>) → çift kilidi (profilin yoksa 403, karşı taraf yoksa 404
/// <c>player.not_found</c>) → aralarındaki bekleyen maç davetlerinin maçları kilitlenir (Id sırasıyla) → arkadaşlık biter, açık
/// istekler silinir, davetler geri çekilir, engel yazılır. Hiçbirine bildirim yok; engellenen hiçbir yerde öğrenmez.
/// </summary>
public sealed class BlockPlayerHandler(
    IFriendRepository friends, IMatchRepository matches, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task HandleAsync(BlockPlayerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.PlayerId == command.ActorId)
        {
            throw FriendErrors.BlockSelf();
        }

        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await FriendLocks.LockPairAsync(friends, command.ActorId, command.PlayerId, PlayerErrors.NotFound, ct);
            await BlockSteps.RunAsync(friends, matches, command.ActorId, command.PlayerId, timeProvider.GetUtcNow(), ct);
        }, cancellationToken);
    }
}

public sealed record UnblockPlayerCommand(Guid ActorId, Guid PlayerId);

/// <summary>Engeli kaldır. Arkadaşlık geri gelmez (B8); bildirim kaydı (Dilim 26 bildir) kalır. Tekrar çağrılabilir.</summary>
public sealed class UnblockPlayerHandler(IFriendRepository friends, IUnitOfWork unitOfWork)
{
    public Task HandleAsync(UnblockPlayerCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(ct => friends.UnblockAsync(command.ActorId, command.PlayerId, ct), cancellationToken);
    }
}

/// <summary>
/// Engelin adımları (B4), çift kilitlendikten sonra; hem "Engelle" hem "Bildir" (A8: bildir = engelle) aynı adımları çalıştırır.
/// Davetlerin maçları önce kilitlenir (GetManyForUpdateAsync takip edilen varlık yokken çağrılmalı: çift kilidinden hemen sonra,
/// ya da arada yalnızca takipsiz sorgular).
/// </summary>
internal static class BlockSteps
{
    public static async Task RunAsync(
        IFriendRepository friends, IMatchRepository matches, Guid blockerId, Guid blockedId, DateTimeOffset now, CancellationToken ct)
    {
        // Davetin maçı da kilitlenir: aynı anda kabul edilen davetle yarışmasın (kabul de maçı kilitler).
        var matchIds = await friends.ListPendingInvitationMatchIdsAsync(blockerId, blockedId, ct);
        var locked = (await matches.GetManyForUpdateAsync(matchIds, ct)).ToDictionary(m => m.Id);

        var pair = await friends.GetPairAsync(blockerId, blockedId, ct);
        var outcome = FriendshipPolicy.Block(blockerId, blockedId, pair, await friends.IsBlockedByAsync(blockerId, blockedId, ct), now);

        if (outcome.EndedFriendship is { } friendship)
        {
            friends.Remove(friendship);
        }

        foreach (var request in outcome.RemovedRequests)
        {
            friends.Remove(request);
        }

        if (outcome.Created is { } block)
        {
            friends.Add(block);
        }

        foreach (var invitation in await friends.GetPendingInvitationsAsync(blockerId, blockedId, ct))
        {
            // Kilitten sonra gelen yeni bir davet kilitli listede olmayabilir; o maç kilitlenmediği için dokunulmaz.
            if (locked.TryGetValue(invitation.MatchId, out var match))
            {
                RequestPolicy.WithdrawForBlock(match, invitation, blockerId, blockedId, now);
            }
        }
    }
}
