using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>Kaydetmez. Aynı (maç, puanlayan, puanlanan) için ikinci puanı ayrıca unique index de reddeder (yarış yedeği).</summary>
internal sealed class RatingRepository(HalisahaDbContext context) : IRatingRepository
{
    public async Task<IReadOnlyList<Rating>> GetRaterHistoryAsync(Guid matchId, Guid raterId, CancellationToken cancellationToken) =>
        await context.Ratings
            .AsNoTracking()
            .Where(r => r.MatchId == matchId && r.RaterId == raterId)
            .ToListAsync(cancellationToken);

    public void Add(Rating rating)
    {
        ArgumentNullException.ThrowIfNull(rating);
        context.Ratings.Add(rating);
    }
}
