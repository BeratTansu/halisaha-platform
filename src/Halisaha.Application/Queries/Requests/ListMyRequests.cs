using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Requests;

/// <summary>Veritabanından gelen ham satır: bekleyen isteğim ve maçın saklanan gerçekleri. Görünen durumu handler hesaplar.</summary>
public sealed record MyRequestRow(
    Guid RequestId,
    Guid MatchId,
    MatchStatus Status,
    DateTimeOffset StartsAt,
    int Capacity,
    int ExternalPlayerCount,
    int RosterCount,
    string VenueName,
    string DistrictName,
    string OrganizerDisplayName,
    DateTimeOffset SentAt,
    bool IsWeekly = false);

/// <summary>Bekleyen bir isteğim: hangi maç, ne zaman, nerede, organizatör kim, şu an ne durumda, kaç kişi eksik.</summary>
public sealed record MyRequestResult(
    Guid RequestId,
    Guid MatchId,
    DateTimeOffset StartsAt,
    string VenueName,
    string DistrictName,
    string OrganizerDisplayName,
    MatchState State,
    int MissingPlayers,
    DateTimeOffset SentAt,
    bool IsWeekly = false);

public sealed record ListMyInvitationsQuery(Guid ActorId);

public sealed record ListMyApplicationsQuery(Guid ActorId);

/// <summary>
/// Gelen kutusu (Dilim 10): bana gelen bekleyen davetler. Kabul ve ret mevcut endpoint'lerle:
/// <c>POST /api/matches/{matchId}/requests/{invitationId}/accept|reject</c>.
/// </summary>
public sealed class ListMyInvitationsHandler(IMatchRequestQueries requests, TimeProvider timeProvider)
{
    public Task<IReadOnlyList<MyRequestResult>> HandleAsync(ListMyInvitationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return MyRequests.ListAsync(requests, timeProvider, query.ActorId, RequestType.Invitation, cancellationToken);
    }
}

/// <summary>
/// Başvurularım (Dilim 10): gönderdiğim, organizatörün henüz cevaplamadığı başvurular. Geri çekme mevcut endpoint'le:
/// <c>POST /api/matches/{matchId}/requests/{applicationId}/withdraw</c>.
/// </summary>
public sealed class ListMyApplicationsHandler(IMatchRequestQueries requests, TimeProvider timeProvider)
{
    public Task<IReadOnlyList<MyRequestResult>> HandleAsync(ListMyApplicationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return MyRequests.ListAsync(requests, timeProvider, query.ActorId, RequestType.Application, cancellationToken);
    }
}

/// <summary>
/// İki liste aynı soruyu iki yönden sorar ("neyim bekliyor?"), tek tanım. Durum saklanmaz, <see cref="MatchStates.Of"/>
/// ile hesaplanır: dolu maçınki "Full" görünür (kabul 409 olur), iptal edilmiş maçınki "Cancelled".
/// </summary>
internal static class MyRequests
{
    public static async Task<IReadOnlyList<MyRequestResult>> ListAsync(
        IMatchRequestQueries requests, TimeProvider timeProvider, Guid actorId, RequestType type, CancellationToken cancellationToken)
    {
        if (actorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(actorId));
        }

        var now = timeProvider.GetUtcNow();
        var rows = await requests.ListMyPendingAsync(actorId, type, now, cancellationToken);

        return [.. rows.Select(row =>
        {
            var missing = Math.Max(0, Match.CountMissing(row.Capacity, row.ExternalPlayerCount, row.RosterCount));
            return new MyRequestResult(
                row.RequestId, row.MatchId, row.StartsAt, row.VenueName, row.DistrictName, row.OrganizerDisplayName,
                MatchStates.Of(row.Status, row.StartsAt, missing, now), missing, row.SentAt, row.IsWeekly);
        })];
    }
}
