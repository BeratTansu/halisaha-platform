using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;

namespace Halisaha.Application.Queries.Requests;

/// <summary>Veritabanından gelen ham satır: maçın saklanan gerçekleri. Görünen durumu handler hesaplar.</summary>
public sealed record MyInvitationRow(
    Guid InvitationId,
    Guid MatchId,
    MatchStatus Status,
    DateTimeOffset StartsAt,
    int Capacity,
    int ExternalPlayerCount,
    int RosterCount,
    string VenueName,
    string DistrictName,
    string OrganizerDisplayName,
    DateTimeOffset InvitedAt);

/// <summary>Gelen bir davet: hangi maç, ne zaman, nerede, kim davet etti, şu an ne durumda, kaç kişi eksik.</summary>
public sealed record MyInvitationResult(
    Guid InvitationId,
    Guid MatchId,
    DateTimeOffset StartsAt,
    string VenueName,
    string DistrictName,
    string OrganizerDisplayName,
    MatchState State,
    int MissingPlayers,
    DateTimeOffset InvitedAt);

public sealed record ListMyInvitationsQuery(Guid ActorId);

/// <summary>
/// Gelen kutusu (Dilim 10). Kabul ve ret mevcut endpoint'lerle: <c>POST /api/matches/{matchId}/requests/{invitationId}/accept|reject</c>.
/// Durum saklanmaz, <see cref="MatchStates.Of"/> ile hesaplanır: dolu maçın daveti "Full" görünür (kabul 409 olur), iptal
/// edilmiş maçınki "Cancelled".
/// </summary>
public sealed class ListMyInvitationsHandler(IMatchRequestQueries requests, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<MyInvitationResult>> HandleAsync(ListMyInvitationsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (query.ActorId == Guid.Empty)
        {
            throw new ArgumentException("ActorId is required.", nameof(query));
        }

        var now = timeProvider.GetUtcNow();
        var rows = await requests.ListMyInvitationsAsync(query.ActorId, now, cancellationToken);

        return [.. rows.Select(row =>
        {
            var missing = Math.Max(0, Match.CountMissing(row.Capacity, row.ExternalPlayerCount, row.RosterCount));
            return new MyInvitationResult(
                row.InvitationId, row.MatchId, row.StartsAt, row.VenueName, row.DistrictName, row.OrganizerDisplayName,
                MatchStates.Of(row.Status, row.StartsAt, missing, now), missing, row.InvitedAt);
        })];
    }
}
