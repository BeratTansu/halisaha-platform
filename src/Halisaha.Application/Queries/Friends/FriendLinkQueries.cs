using Halisaha.Application.Abstractions.Friends;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Errors;

namespace Halisaha.Application.Queries.Friends;

/// <summary>Bağlantı satırının okunan hâli: sahibi ("Ad S."), süresi, iptali, kaç kişi katıldı.</summary>
public sealed record FriendLinkRow(Guid Id, Guid OwnerId, string OwnerName, DateTimeOffset ExpiresAt, DateTimeOffset? RevokedAt, int JoinedCount)
{
    public bool IsActiveAt(DateTimeOffset now) => RevokedAt is null && now < ExpiresAt;
}

/// <summary>Sahibine bağlantısı: paylaşılacak belirteç, ne zamana kadar, kaç kişi katıldı.</summary>
public sealed record MyFriendLinkResult(string Token, DateTimeOffset ExpiresAt, int JoinedCount);

public sealed record GetMyFriendLinkQuery(Guid ActorId);

/// <summary>Etkin bağlantın; yoksa ya da süresi dolduysa <c>null</c>. Belirteç her okumada yeniden üretilir (saklanmaz).</summary>
public sealed class GetMyFriendLinkHandler(IFriendQueries queries, IFriendLinkTokens tokens, TimeProvider timeProvider)
{
    public async Task<MyFriendLinkResult?> HandleAsync(GetMyFriendLinkQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var link = await queries.GetOwnLinkAsync(query.ActorId, cancellationToken);
        return link is not null && link.IsActiveAt(timeProvider.GetUtcNow())
            ? new MyFriendLinkResult(tokens.Issue(link.Id), link.ExpiresAt, link.JoinedCount)
            : null;
    }
}

/// <summary>Bağlantı sayfasında görünen: kim seni ekliyor ("Ad S."), bağlantı ne zamana kadar geçerli.</summary>
public sealed record FriendLinkPreviewResult(Guid OwnerId, string OwnerName, DateTimeOffset ExpiresAt);

/// <param name="ViewerId">Giriş yapmış biri açtıysa; anonimse <c>null</c>.</param>
public sealed record PreviewFriendLinkQuery(string? Token, Guid? ViewerId);

/// <summary>
/// Giriş gerekmez (kayıt olmadan önce de görülür). Geçersiz, süresi dolmuş, iptal edilmiş ya da sahibi seni engellemişse 404
/// <c>friend.link_invalid</c>; hepsi aynı (A7).
/// </summary>
public sealed class PreviewFriendLinkHandler(IFriendQueries queries, IFriendLinkTokens tokens, TimeProvider timeProvider)
{
    public async Task<FriendLinkPreviewResult> HandleAsync(PreviewFriendLinkQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (!tokens.TryRead(query.Token, out var linkId)
            || await queries.GetLinkAsync(linkId, cancellationToken) is not { } link
            || !link.IsActiveAt(timeProvider.GetUtcNow())
            || (query.ViewerId is { } viewer && viewer != link.OwnerId && await queries.IsBlockedAsync(viewer, link.OwnerId, cancellationToken)))
        {
            throw FriendErrors.LinkInvalid();
        }

        return new FriendLinkPreviewResult(link.OwnerId, link.OwnerName, link.ExpiresAt);
    }
}
