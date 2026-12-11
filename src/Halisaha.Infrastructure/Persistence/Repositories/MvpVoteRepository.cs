using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <inheritdoc cref="IMvpVoteRepository"/>
internal sealed class MvpVoteRepository(HalisahaDbContext context) : IMvpVoteRepository
{
    public async Task<IReadOnlyList<MvpVote>> GetForMatchAsync(Guid matchId, CancellationToken cancellationToken) =>
        await context.MvpVotes.AsNoTracking().Where(v => v.MatchId == matchId).ToListAsync(cancellationToken);

    public void Add(MvpVote vote)
    {
        ArgumentNullException.ThrowIfNull(vote);
        context.MvpVotes.Add(vote);
    }

    public async Task<IReadOnlyList<Guid>> GetMatchesDueForRevealAsync(DateTimeOffset completedBefore, CancellationToken cancellationToken) =>
        await context.Matches
            .Where(m => m.Status == MatchStatus.Completed && m.MvpRevealedAt == null && m.CompletedAt < completedBefore
                && context.MvpVotes.Any(v => v.MatchId == m.Id))
            .OrderBy(m => m.CompletedAt)
            .Select(m => m.Id)
            .ToListAsync(cancellationToken);
}
