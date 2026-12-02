using System.Reflection;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Tests.Fakes;

/// <summary>Bellekte sahalar. Gerçek izleme (tracking) ve UPDATE Infrastructure testlerinde kanıtlandı.</summary>
public sealed class FakeVenueRepository(CallLog log, FakeUnitOfWork unitOfWork) : IVenueRepository
{
    public List<Venue> Added { get; } = [];

    public Dictionary<int, Venue> Stored { get; } = [];

    /// <summary>Var olan bir sahayı Id'siyle kurar (Id'yi normalde veritabanı üretir; burada reflection ile).</summary>
    public Venue Seed(int id, bool active = true)
    {
        var venue = new Venue("Arena", "Moda Cd. 1", 40.98, 29.03, 34001);
        typeof(Venue).GetProperty(nameof(Venue.Id))!.SetValue(venue, id);
        if (!active)
        {
            venue.Deactivate();
        }

        Stored[id] = venue;
        return venue;
    }

    public void Add(Venue venue)
    {
        log.Record(unitOfWork.InTransaction ? "venues.add (in transaction)" : "venues.add (OUTSIDE transaction)");
        Added.Add(venue);
    }

    public Task<Venue?> GetAsync(int venueId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "venues.get (in transaction)" : "venues.get (OUTSIDE transaction)");
        return Task.FromResult(Stored.GetValueOrDefault(venueId));
    }
}
