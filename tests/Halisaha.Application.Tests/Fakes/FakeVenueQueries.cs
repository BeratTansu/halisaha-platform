using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Venues;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeVenueQueries : IVenueQueries
{
    public IReadOnlyList<VenueResult> List { get; set; } = [];

    public VenueResult? Single { get; set; }

    public int? ReceivedDistrictId { get; private set; }

    public int? ReceivedVenueId { get; private set; }

    public Task<IReadOnlyList<VenueResult>> ListActiveAsync(int? districtId, CancellationToken cancellationToken)
    {
        ReceivedDistrictId = districtId;
        return Task.FromResult(List);
    }

    public Task<VenueResult?> GetAsync(int venueId, CancellationToken cancellationToken)
    {
        ReceivedVenueId = venueId;
        return Task.FromResult(Single);
    }
}
