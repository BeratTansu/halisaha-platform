using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Locations;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Infrastructure.Persistence.Queries;

internal sealed class LocationQueries(HalisahaDbContext context) : ILocationQueries
{
    // AnyAsync entity yüklemez (SELECT EXISTS); change tracker'a bir şey girmez.
    public Task<bool> DistrictExistsAsync(int districtId, CancellationToken cancellationToken) =>
        context.Districts.AnyAsync(d => d.Id == districtId, cancellationToken);

    // Projeksiyon: entity yüklenmez, yalnızca Id ve ad okunur.
    public async Task<IReadOnlyList<LocationOption>> ListProvincesAsync(CancellationToken cancellationToken) =>
        await context.Provinces
            .Select(p => new LocationOption(p.Id, p.Name))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LocationOption>?> ListDistrictsAsync(int provinceId, CancellationToken cancellationToken)
    {
        // İki kısa sorgu: önce il var mı, sonra ilçeler. Boş liste "il yok" ile karışmasın diye.
        if (!await context.Provinces.AnyAsync(p => p.Id == provinceId, cancellationToken))
        {
            return null;
        }

        return await context.Districts
            .Where(d => d.ProvinceId == provinceId)
            .Select(d => new LocationOption(d.Id, d.Name))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DistrictInfo>> GetDistrictsAsync(
        IReadOnlyCollection<int> districtIds, CancellationToken cancellationToken)
    {
        var ids = districtIds.Distinct().ToList();
        return await context.Districts
            .Where(d => ids.Contains(d.Id))
            .Select(d => new DistrictInfo(d.Id, d.Name, d.ProvinceId))
            .ToListAsync(cancellationToken);
    }
}
