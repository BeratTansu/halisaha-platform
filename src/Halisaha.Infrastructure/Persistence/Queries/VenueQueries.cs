using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.GetMe;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

/// <summary>
/// Saha sorguları tek SQL komutu: projeksiyon il ve ilçeyi JOIN ile getirir, entity change tracker'a girmez.
/// Filtreler <see cref="IQueryable{T}"/> üzerinde birleştirilir; SQL'e çevrilir, veritabanında çalışır.
/// </summary>
internal sealed class VenueQueries(HalisahaDbContext context) : IVenueQueries
{
    public async Task<IReadOnlyList<VenueResult>> ListActiveAsync(int? districtId, CancellationToken cancellationToken)
    {
        // IQueryable: henüz SQL çalışmadı, yalnızca sorgu tarif ediliyor. Koşullu Where, SQL'in WHERE'ine eklenir.
        // IEnumerable'a (ör. ToList) erken geçilseydi bütün sahalar belleğe çekilip orada süzülürdü.
        var venues = context.Venues.Where(v => v.IsActive);
        if (districtId is { } id)
        {
            venues = venues.Where(v => v.DistrictId == id);
        }

        // Id ikinci sıralama: aynı adlı iki saha her sorguda aynı sırada gelsin.
        return await Project(venues.OrderBy(v => v.Name).ThenBy(v => v.Id)).ToListAsync(cancellationToken);
    }

    public Task<VenueResult?> GetAsync(int venueId, CancellationToken cancellationToken) =>
        Project(context.Venues.Where(v => v.Id == venueId)).SingleOrDefaultAsync(cancellationToken);

    // Liste ve detay aynı alanları aynı biçimde döner: projeksiyon tek yerde.
    private static IQueryable<VenueResult> Project(IQueryable<Venue> venues) =>
        venues.Select(v => new VenueResult(
            v.Id,
            v.Name,
            v.Address,
            v.Latitude,
            v.Longitude,
            v.IsActive,
            new LocationSummary(v.District!.Id, v.District.Name),
            new LocationSummary(v.District.Province!.Id, v.District.Province.Name))
        {
            Phone = v.Phone, Cover = v.Cover, TeamSizes = v.TeamSizes, HasShower = v.HasShower, HasParking = v.HasParking,
        });
}
