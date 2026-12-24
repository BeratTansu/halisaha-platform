using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>Kaydetmez. Bekleyen istek tekliği ayrıca veritabanında da korunur (partial unique index, yedek).</summary>
internal sealed class MatchRequestRepository(HalisahaDbContext context) : IMatchRequestRepository
{
    public async Task<IReadOnlyList<MatchRequest>> GetPairHistoryAsync(
        Guid matchId, Guid playerId, CancellationToken cancellationToken) =>
        await context.MatchRequests
            .AsNoTracking()
            .Where(r => r.MatchId == matchId && r.PlayerId == playerId)
            .ToListAsync(cancellationToken);

    public Task<MatchRequest?> GetAsync(Guid requestId, Guid matchId, CancellationToken cancellationToken) =>
        context.MatchRequests.SingleOrDefaultAsync(r => r.Id == requestId && r.MatchId == matchId, cancellationToken);

    public Task<int> CountPendingInvitationsAsync(Guid matchId, CancellationToken cancellationToken) =>
        context.MatchRequests.CountAsync(
            r => r.MatchId == matchId && r.Type == RequestType.Invitation && r.Status == RequestStatus.Pending, cancellationToken);

    // İzlenen: hesap silme bunları geri çeker ya da reddeder.
    public async Task<IReadOnlyList<MatchRequest>> GetPendingOfPlayerAsync(
        Guid playerId, IReadOnlyCollection<Guid> matchIds, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(matchIds);
        if (matchIds.Count == 0)
        {
            return [];
        }

        var ids = matchIds.ToArray();
        return await context.MatchRequests
            .Where(r => r.PlayerId == playerId && r.Status == RequestStatus.Pending && ids.Contains(r.MatchId))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetPendingPlayerIdsAsync(Guid matchId, CancellationToken cancellationToken) =>
        await context.MatchRequests
            .Where(r => r.MatchId == matchId && r.Status == RequestStatus.Pending)
            .Select(r => r.PlayerId)
            .Distinct()
            .ToListAsync(cancellationToken);

    public void Add(MatchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        context.MatchRequests.Add(request);
    }
}
