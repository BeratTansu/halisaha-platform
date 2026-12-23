using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Friends;

/// <summary>Bir arkadaş, listede: "Ad S.", birinci pozisyon, ne zamandan beri.</summary>
public sealed record FriendResult(Guid UserId, string DisplayName, Position Position, DateTimeOffset Since)
{
    /// <summary>Dilim 29: forma rengi ve numarası; seçilmediyse <c>null</c> (baş harfler görünür).</summary>
    public JerseySummary? Jersey { get; init; }
}

public sealed record ListFriendsQuery(Guid ActorId);

public sealed class ListFriendsHandler(IFriendQueries friends)
{
    public Task<IReadOnlyList<FriendResult>> HandleAsync(ListFriendsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return friends.ListAsync(query.ActorId, cancellationToken);
    }
}

/// <summary>Sorgunun ham satırı: istek ve karşı tarafın görünen bilgisi. Hangisinin görüneceğine handler domain kuralıyla karar verir.</summary>
public sealed record FriendRequestRow(FriendRequest Request, string OtherName, Position OtherPosition);

/// <summary>"Gönderilenler"de bir isteğin durumu: cevap bekliyor ya da sonuçlanmadı (B2: ret de süresi dolmak da aynı görünür).</summary>
public enum OutgoingRequestState { Pending = 1, Unresolved = 2 }

public sealed record IncomingFriendRequest(Guid Id, Guid SenderId, string SenderName, Position SenderPosition, DateTimeOffset SentAt);

public sealed record OutgoingFriendRequest(
    Guid Id, Guid RecipientId, string RecipientName, Position RecipientPosition, DateTimeOffset SentAt, OutgoingRequestState State);

public sealed record FriendRequestsResult(IReadOnlyList<IncomingFriendRequest> Incoming, IReadOnlyList<OutgoingFriendRequest> Outgoing);

public sealed record ListFriendRequestsQuery(Guid ActorId);

/// <summary>
/// Gelen: açık istekler (süresi dolan düşer). Gönderilen: açıklar ve sonuçlanalı 7 gün olmayanlar "Sonuçlanmadı" (B2: ret
/// söylenmez). En yeni üstte.
/// </summary>
public sealed class ListFriendRequestsHandler(IFriendQueries friends, TimeProvider timeProvider)
{
    public async Task<FriendRequestsResult> HandleAsync(ListFriendRequestsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        var now = timeProvider.GetUtcNow();
        var rows = await friends.ListRequestsAsync(query.ActorId, cancellationToken);

        var incoming = rows
            .Where(r => r.Request.RecipientId == query.ActorId && r.Request.IsOpenAt(now))
            .OrderByDescending(r => r.Request.CreatedAt).ThenBy(r => r.Request.Id)
            .Select(r => new IncomingFriendRequest(r.Request.Id, r.Request.SenderId, r.OtherName, r.OtherPosition, r.Request.CreatedAt))
            .ToList();

        var outgoing = rows
            .Where(r => r.Request.SenderId == query.ActorId && FriendshipPolicy.IsVisibleToSender(r.Request, now))
            .OrderByDescending(r => r.Request.CreatedAt).ThenBy(r => r.Request.Id)
            .Select(r => new OutgoingFriendRequest(
                r.Request.Id, r.Request.RecipientId, r.OtherName, r.OtherPosition, r.Request.CreatedAt,
                r.Request.IsOpenAt(now) ? OutgoingRequestState.Pending : OutgoingRequestState.Unresolved))
            .ToList();

        return new FriendRequestsResult(incoming, outgoing);
    }
}

public sealed record CountOpenFriendRequestsQuery(Guid ActorId);

/// <summary>Sekmedeki rozet (V1 B): bana gelen açık arkadaşlık isteği sayısı.</summary>
public sealed class CountOpenFriendRequestsHandler(IFriendQueries friends, TimeProvider timeProvider)
{
    public Task<int> HandleAsync(CountOpenFriendRequestsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return friends.CountOpenIncomingRequestsAsync(query.ActorId, timeProvider.GetUtcNow() - FriendshipPolicy.RequestLifetime, cancellationToken);
    }
}
