using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Halisaha.Domain.Rules;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>
/// Havuz sorguları (Dilim 27). Bir ilin havuzu birkaç kısa SQL komutuyla okunur (oyuncular, maçlar, meşguller, ilişkiler, engeller,
/// tanıdıklar, havuz davetleri); hiçbiri saklanmış bir sonuç değil. Çiftlerin kuralı ve atama Application/Domain'de.
/// </summary>
internal sealed class PoolQueries(HalisahaDbContext context, SuggestionQueries suggestions) : IPoolQueries
{
    public async Task<PoolFacts> GetAsync(
        int provinceId, DateTimeOffset now, int maxMatches, Guid? onlyPlayerId, CancellationToken cancellationToken)
    {
        var districtIds = await context.Districts.Where(d => d.ProvinceId == provinceId).Select(d => d.Id).ToListAsync(cancellationToken);

        // Müsait, etkin profilli (silinmiş ve askıdaki dışarıda), ilçelerinden biri bu ilde. Bekleyen davet sayısı eşitlik bozucu.
        var players = await (from availability in context.PlayerAvailabilities.AsNoTracking()
                             join profile in context.ActivePlayerProfiles on availability.UserId equals profile.UserId
                             join user in context.Users on availability.UserId equals user.Id
                             where availability.ExpiresAt > now
                                   && availability.DistrictIds.Any(d => districtIds.Contains(d))
                                   && (onlyPlayerId == null || availability.UserId == onlyPlayerId)
                             orderby availability.UserId
                             select new
                             {
                                 Availability = availability,
                                 user.ShortName,
                                 Pending = context.MatchRequests.Count(r => r.PlayerId == availability.UserId
                                                                         && r.Type == RequestType.Invitation
                                                                         && r.Status == RequestStatus.Pending),
                             })
            .ToListAsync(cancellationToken);
        var playerIds = players.Select(p => p.Availability.UserId).ToList();

        // Katılınabilir: aramadaki tanım (MatchQueries.SearchAsync, SuggestionQueries.ListCandidatesAsync).
        var open = context.Matches
            .Where(m => m.Status == MatchStatus.Open
                        && m.IsListed
                        && m.StartsAt > now
                        && m.Capacity > m.Guests.Count() + m.Participations.Count()
                        && m.Venue!.IsActive
                        && m.Venue.District!.ProvinceId == provinceId)
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Take(maxMatches);
        IReadOnlyList<SuggestionMatchRow> rows = playerIds.Count == 0 ? [] : await suggestions.ProjectAsync(open, cancellationToken);
        var organizers = rows.Count == 0
            ? new Dictionary<Guid, Guid>()
            // Projeksiyonla: entity yüklenmez (davet komutu bu sorgudan sonra maçı kilitler; takipte entity kalmamalı).
            : await open.Select(m => new { m.Id, m.OrganizerUserId }).ToDictionaryAsync(m => m.Id, m => m.OrganizerUserId, cancellationToken);
        var matches = rows.Where(r => organizers.ContainsKey(r.Id)).Select(r => new PoolMatchRow(r, organizers[r.Id])).ToList();
        var matchIds = matches.Select(m => m.Match.Id).ToList();
        var organizerIds = organizers.Values.Distinct().ToList();

        var empty = new PoolFacts(
            [.. players.Select(p => new PoolPlayerRow(p.Availability, p.ShortName, p.Pending))], matches,
            new Dictionary<Guid, IReadOnlyList<DateTimeOffset>>(), new HashSet<(Guid, Guid)>(), new HashSet<(Guid, Guid)>(),
            new HashSet<(Guid, Guid)>(), new HashSet<(Guid, Guid)>(), new HashSet<(Guid, Guid)>());
        if (matches.Count == 0 || playerIds.Count == 0)
        {
            return empty;
        }

        var busy = await ListBusyAsync(playerIds, now.AddDays(-1), cancellationToken);

        // İlişki: kadroda; bekleyen isteği (başvuru ya da davet) ya da reddettiği daveti var (davet önerisinin tanımı).
        var inRoster = await context.Set<MatchParticipation>()
            .Where(p => matchIds.Contains(p.MatchId) && playerIds.Contains(p.PlayerId))
            .Select(p => new { p.MatchId, p.PlayerId })
            .ToListAsync(cancellationToken);
        var requested = await context.MatchRequests
            .Where(r => matchIds.Contains(r.MatchId) && playerIds.Contains(r.PlayerId)
                        && (r.Status == RequestStatus.Pending || (r.Type == RequestType.Invitation && r.Status == RequestStatus.Rejected)))
            .Select(r => new { r.MatchId, r.PlayerId })
            .ToListAsync(cancellationToken);

        var blocks = await context.UserBlocks
            .Where(b => (organizerIds.Contains(b.BlockerId) && playerIds.Contains(b.BlockedId))
                        || (playerIds.Contains(b.BlockerId) && organizerIds.Contains(b.BlockedId)))
            .Select(b => new { b.BlockerId, b.BlockedId })
            .ToListAsync(cancellationToken);

        // Tanıdık: arkadaş (çift sıralı saklanır) ya da birlikte oynamış (ikisi de "geldi", tamamlanmış maç).
        var friendships = await context.Friendships
            .Where(f => (organizerIds.Contains(f.UserAId) && playerIds.Contains(f.UserBId))
                        || (playerIds.Contains(f.UserAId) && organizerIds.Contains(f.UserBId)))
            .Select(f => new { f.UserAId, f.UserBId })
            .ToListAsync(cancellationToken);
        var participations = context.Set<MatchParticipation>();
        var together = await (from mine in participations
                              join match in context.Matches on mine.MatchId equals match.Id
                              join other in participations on match.Id equals other.MatchId
                              where organizerIds.Contains(mine.PlayerId)
                                    && playerIds.Contains(other.PlayerId)
                                    && mine.PlayerId != other.PlayerId
                                    && match.Status == MatchStatus.Completed
                                    && mine.Attendance == Attendance.Present
                                    && other.Attendance == Attendance.Present
                              select new { Organizer = mine.PlayerId, Player = other.PlayerId })
            .Distinct()
            .ToListAsync(cancellationToken);

        // D7: bu organizatörlerin maçlarından havuz davetleri; 24 saat içinde gönderilen ya da 7 gün içinde reddedilen.
        var since = now - PoolRules.RejectionCooldown;
        var poolInvitations = await (from request in context.MatchRequests
                                     join match in context.Matches on request.MatchId equals match.Id
                                     where request.Type == RequestType.Invitation
                                           && request.Source == RequestSource.Pool
                                           && playerIds.Contains(request.PlayerId)
                                           && organizerIds.Contains(match.OrganizerUserId)
                                           && (request.CreatedAt > since || request.ClosedAt > since)
                                     select new { match.OrganizerUserId, request.PlayerId, request.CreatedAt, request.Status, request.ClosedAt })
            .ToListAsync(cancellationToken);

        return empty with
        {
            Busy = busy,
            Related = inRoster.Select(r => (r.MatchId, r.PlayerId)).Concat(requested.Select(r => (r.MatchId, r.PlayerId))).ToHashSet(),
            Blocked = blocks.SelectMany(b => new[] { (b.BlockerId, b.BlockedId), (b.BlockedId, b.BlockerId) }).ToHashSet(),
            Known = friendships.SelectMany(f => new[] { (f.UserAId, f.UserBId), (f.UserBId, f.UserAId) })
                .Concat(together.Select(t => (t.Organizer, t.Player)))
                .ToHashSet(),
            PoolInvited = poolInvitations
                .Where(i => i.CreatedAt > now - PoolRules.InvitationWindow)
                .Select(i => (i.OrganizerUserId, i.PlayerId))
                .ToHashSet(),
            PoolRejected = poolInvitations
                .Where(i => i.Status == RequestStatus.Rejected && i.ClosedAt > since)
                .Select(i => (i.OrganizerUserId, i.PlayerId))
                .ToHashSet(),
        };
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<DateTimeOffset>>> ListBusyAsync(
        IReadOnlyCollection<Guid> playerIds, DateTimeOffset startingFrom, CancellationToken cancellationToken)
    {
        var ids = playerIds.Distinct().ToList();
        var rows = await (from participation in context.Set<MatchParticipation>()
                          join match in context.Matches on participation.MatchId equals match.Id
                          where ids.Contains(participation.PlayerId)
                                && match.Status != MatchStatus.Cancelled
                                && match.StartsAt >= startingFrom
                          select new { participation.PlayerId, match.StartsAt })
            .ToListAsync(cancellationToken);

        return rows.GroupBy(r => r.PlayerId).ToDictionary(g => g.Key, g => (IReadOnlyList<DateTimeOffset>)[.. g.Select(r => r.StartsAt)]);
    }
}
