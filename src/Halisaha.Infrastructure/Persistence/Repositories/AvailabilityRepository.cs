using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>Müsaitlik satırları (Dilim 27). Silmeler tek komut; açık bir transaction varsa onun içinde.</summary>
internal sealed class AvailabilityRepository(HalisahaDbContext context) : IAvailabilityRepository
{
    public Task<PlayerAvailability?> GetAsync(Guid userId, CancellationToken cancellationToken) =>
        context.PlayerAvailabilities.SingleOrDefaultAsync(a => a.UserId == userId, cancellationToken);

    public void Add(PlayerAvailability availability) => context.PlayerAvailabilities.Add(availability);

    public Task<int> DeleteAsync(Guid userId, CancellationToken cancellationToken) =>
        context.PlayerAvailabilities.Where(a => a.UserId == userId).ExecuteDeleteAsync(cancellationToken);

    public Task<int> DeleteExpiredAsync(DateTimeOffset now, CancellationToken cancellationToken) =>
        context.PlayerAvailabilities.Where(a => a.ExpiresAt <= now).ExecuteDeleteAsync(cancellationToken);
}
