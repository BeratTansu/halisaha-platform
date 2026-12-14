using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Queries.Locations;

namespace Halisaha.Application.Tests.Fakes;

public sealed class FakeLocationQueries(CallLog log, FakeUnitOfWork unitOfWork) : ILocationQueries
{
    public bool DistrictExists { get; set; } = true;

    public int? ReceivedDistrictId { get; private set; }

    public Task<bool> DistrictExistsAsync(int districtId, CancellationToken cancellationToken)
    {
        log.Record(unitOfWork.InTransaction ? "locations.district_exists (in transaction)" : "locations.district_exists");
        ReceivedDistrictId = districtId;
        return Task.FromResult(DistrictExists);
    }

    public IReadOnlyList<LocationOption> Provinces { get; set; } = [];

    /// <summary>null = il yok.</summary>
    public IReadOnlyList<LocationOption>? Districts { get; set; } = [];

    public int? ReceivedProvinceId { get; private set; }

    public Task<IReadOnlyList<LocationOption>> ListProvincesAsync(CancellationToken cancellationToken)
    {
        log.Record("locations.list_provinces");
        return Task.FromResult(Provinces);
    }

    public Task<IReadOnlyList<LocationOption>?> ListDistrictsAsync(int provinceId, CancellationToken cancellationToken)
    {
        log.Record("locations.list_districts");
        ReceivedProvinceId = provinceId;
        return Task.FromResult(Districts);
    }

    /// <summary>Dilim 27: bilinen ilçeler ve illeri; verilenlerden burada olanlar döner.</summary>
    public List<DistrictInfo> KnownDistricts { get; } = [];

    public Task<IReadOnlyList<DistrictInfo>> GetDistrictsAsync(IReadOnlyCollection<int> districtIds, CancellationToken cancellationToken)
    {
        log.Record("locations.get_districts");
        return Task.FromResult<IReadOnlyList<DistrictInfo>>([.. KnownDistricts.Where(d => districtIds.Contains(d.Id))]);
    }
}
