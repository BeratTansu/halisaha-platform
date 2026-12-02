using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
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

    public void Add(MatchRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        context.MatchRequests.Add(request);
    }
}
