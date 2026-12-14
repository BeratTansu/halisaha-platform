using Halisaha.Application.Abstractions.Friends;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;
using Halisaha.Application.Queries.Friends;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Errors;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Commands.Friends;

public sealed record CreateFriendLinkCommand(Guid ActorId);

/// <summary>
/// Yeni bağlantı aç; eskisi (varsa) aynı anda geçersiz olur (A3). Kendi profil satırı kilitlenir: aynı anda iki "yeni bağlantı"
/// sırayla çalışır, kişinin tek etkin bağlantısı kalır.
/// </summary>
public sealed class CreateFriendLinkHandler(
    IFriendRepository friends, IFriendLinkTokens tokens, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task<MyFriendLinkResult> HandleAsync(CreateFriendLinkCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        FriendLink? created = null;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            if (!(await friends.LockPlayersAsync([command.ActorId], ct)).Contains(command.ActorId))
            {
                throw ProfileErrors.Required();
            }

            var now = timeProvider.GetUtcNow();
            await friends.RevokeLinksAsync(command.ActorId, now, ct);
            created = new FriendLink(command.ActorId, now);
            friends.Add(created);
        }, cancellationToken);

        return new MyFriendLinkResult(tokens.Issue(created!.Id), created.ExpiresAt, 0);
    }
}

public sealed record RevokeFriendLinkCommand(Guid ActorId);

/// <summary>Bağlantını iptal et. Tekrar çağrılabilir (bağlantı yoksa da 204).</summary>
public sealed class RevokeFriendLinkHandler(IFriendRepository friends, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public Task HandleAsync(RevokeFriendLinkCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        return unitOfWork.ExecuteInTransactionAsync(
            ct => friends.RevokeLinksAsync(command.ActorId, timeProvider.GetUtcNow(), ct), cancellationToken);
    }
}

/// <summary>Sonuç: kiminle arkadaş oldun; <see cref="AlreadyFriends"/> zaten arkadaştınız (bağlantıya ikinci dokunuş).</summary>
public sealed record AcceptFriendLinkResult(Guid FriendId, string DisplayName, bool AlreadyFriends);

public sealed record AcceptFriendLinkCommand(Guid ActorId, string? Token);

/// <summary>
/// Bağlantı sayfasındaki "arkadaş ol" dokunuşu (B1). Sıra: belirteç ve bağlantı (404 <c>friend.link_invalid</c>) → çift kilidi
/// (profilin yoksa 403; sahibi silinmişse 404) → FriendshipPolicy.JoinByLink (kendi bağlantın 400; geçersiz ya da engel 404;
/// 500 sınırı 409) → arkadaşlık + çiftin açık istekleri silinir.
/// </summary>
public sealed class AcceptFriendLinkHandler(
    IFriendQueries queries, IFriendRepository friends, IFriendLinkTokens tokens, IUnitOfWork unitOfWork, TimeProvider timeProvider)
{
    public async Task<AcceptFriendLinkResult> HandleAsync(AcceptFriendLinkCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (!tokens.TryRead(command.Token, out var linkId) || await queries.GetLinkAsync(linkId, cancellationToken) is not { } row)
        {
            throw FriendErrors.LinkInvalid();
        }

        if (row.OwnerId == command.ActorId)
        {
            throw FriendErrors.Self();
        }

        var alreadyFriends = false;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            await FriendLocks.LockPairAsync(friends, command.ActorId, row.OwnerId, FriendErrors.LinkInvalid, ct);
            var now = timeProvider.GetUtcNow();
            var link = await friends.GetLinkAsync(linkId, ct) ?? throw FriendErrors.LinkInvalid();
            var pair = await friends.GetPairAsync(row.OwnerId, command.ActorId, ct);
            var friendship = FriendshipPolicy.JoinByLink(
                link, command.ActorId, pair,
                await friends.CountFriendsAsync(row.OwnerId, ct),
                await friends.CountFriendsAsync(command.ActorId, ct),
                now);

            if (friendship is null)
            {
                alreadyFriends = true;
                return;
            }

            friends.Add(friendship);
            foreach (var request in pair.Requests.Where(r => r.Status == FriendRequestStatus.Pending))
            {
                friends.Remove(request);
            }
        }, cancellationToken);

        return new AcceptFriendLinkResult(row.OwnerId, row.OwnerName, alreadyFriends);
    }
}
