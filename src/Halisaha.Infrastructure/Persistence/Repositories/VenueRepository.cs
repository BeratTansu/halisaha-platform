using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Repositories;

/// <summary>Kaydetmez: yalnızca context'e ekler ya da izlenen sahayı yükler. SaveChanges ve commit UnitOfWork'ün işidir.</summary>
internal sealed class VenueRepository(HalisahaDbContext context) : IVenueRepository
{
    public void Add(Venue venue)
    {
        ArgumentNullException.ThrowIfNull(venue);
        context.Venues.Add(venue);
    }

    // AsNoTracking yok: handler sahayı değiştirecek, EF değişikliği görüp UPDATE üretmeli.
    public Task<Venue?> GetAsync(int venueId, CancellationToken cancellationToken) =>
        context.Venues.SingleOrDefaultAsync(v => v.Id == venueId, cancellationToken);
}
