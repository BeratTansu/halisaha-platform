using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>Kaydetmez: yalnızca context'e ekler. SaveChanges ve commit UnitOfWork'ün işidir.</summary>
internal sealed class MatchRepository(HalisahaDbContext context) : IMatchRepository
{
    // Katılımlar Match.Participations üzerinden aggregate'le birlikte eklenir; ayrı DbSet yok (Karar 10).
    public void Add(Match match)
    {
        ArgumentNullException.ThrowIfNull(match);
        context.Matches.Add(match);
    }
}
