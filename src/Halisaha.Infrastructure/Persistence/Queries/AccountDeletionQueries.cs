using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Me;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>Hesap silmenin önizlemesi (Dilim 17): dört kısa sorgu, entity yüklenmez.</summary>
internal sealed class AccountDeletionQueries(HalisahaDbContext context) : IAccountDeletionQueries
{
    public async Task<DeletionPreview> GetPreviewAsync(Guid playerId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var participations = context.Set<MatchParticipation>();
        var upcoming = context.Matches.Where(m => m.Status == MatchStatus.Open && m.StartsAt > now);

        var organized = await upcoming
            .Where(m => m.OrganizerUserId == playerId)
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => new DeletionMatch(m.Id, m.StartsAt, m.Venue!.Name, m.Participations.Count(p => p.PlayerId != playerId)))
            .ToListAsync(cancellationToken);

        var joined = await upcoming
            .Where(m => m.OrganizerUserId != playerId && m.Participations.Any(p => p.PlayerId == playerId))
            .OrderBy(m => m.StartsAt).ThenBy(m => m.Id)
            .Select(m => new DeletionMatch(m.Id, m.StartsAt, m.Venue!.Name, m.Participations.Count(p => p.PlayerId != m.OrganizerUserId)))
            .ToListAsync(cancellationToken);

        var pending = await (from request in context.MatchRequests
                             join match in upcoming on request.MatchId equals match.Id
                             where request.PlayerId == playerId && request.Status == RequestStatus.Pending
                             orderby match.StartsAt, request.Id
                             select new DeletionRequest(request.Id, request.MatchId, request.Type == RequestType.Application))
            .ToListAsync(cancellationToken);

        var played = await (from participation in participations
                            join match in context.Matches on participation.MatchId equals match.Id
                            where participation.PlayerId == playerId && match.Status == MatchStatus.Completed
                            select participation)
            .CountAsync(cancellationToken);

        return new DeletionPreview(organized, joined, pending, played);
    }
}
