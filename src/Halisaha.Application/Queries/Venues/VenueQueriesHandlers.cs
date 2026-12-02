using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Queries.Venues;

/// <summary>Aktif sahaların listesi. Kullanıcıya özel değil: ActorId taşımaz (L2b), giriş yapmış herkes görür.</summary>
public sealed record ListVenuesQuery(int? DistrictId);

public sealed class ListVenuesHandler(IVenueQueries venues)
{
    public Task<IReadOnlyList<VenueResult>> HandleAsync(ListVenuesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return venues.ListActiveAsync(query.DistrictId, cancellationToken);
    }
}

public sealed record GetVenueQuery(int VenueId);

public sealed class GetVenueHandler(IVenueQueries venues)
{
    /// <summary>Pasif saha da döner. Yoksa 404 <c>venue.not_found</c>.</summary>
    public async Task<VenueResult> HandleAsync(GetVenueQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        return await venues.GetAsync(query.VenueId, cancellationToken) ?? throw VenueErrors.NotFound();
    }
}
