using Halisaha.Application.Queries.Locations;
using Halisaha.Application.Tests.Fakes;
using Halisaha.Domain.Common;

namespace Halisaha.Application.Tests.Queries.Locations;

/// <summary>İl/ilçe listeleri (Dilim 12): Türkçe alfabe sırası ve olmayan il.</summary>
public sealed class ListLocationsHandlerTests
{
    private readonly CallLog _log = new();
    private readonly FakeLocationQueries _locations;

    public ListLocationsHandlerTests()
    {
        _locations = new FakeLocationQueries(_log, new FakeUnitOfWork(_log));
    }

    [Fact]
    public async Task Provinces_AreInTurkishAlphabeticalOrder()
    {
        // Sıradan (ordinal) sıralama Ç, İ, Ö, Ş, Ü'yü Z'den sonraya atar.
        _locations.Provinces =
        [
            new(35, "İzmir"), new(67, "Zonguldak"), new(19, "Çorum"), new(34, "İstanbul"),
            new(6, "Ankara"), new(52, "Ordu"), new(53, "Rize"), new(55, "Samsun"), new(63, "Şanlıurfa"),
            new(64, "Uşak"), new(48, "Muğla"), new(20, "Denizli"), new(32, "Isparta"),
        ];

        var provinces = await new ListProvincesHandler(_locations).HandleAsync(CancellationToken.None);

        Assert.Equal(
            ["Ankara", "Çorum", "Denizli", "Isparta", "İstanbul", "İzmir", "Muğla", "Ordu", "Rize", "Samsun", "Şanlıurfa", "Uşak", "Zonguldak"],
            provinces.Select(p => p.Name));
    }

    [Fact]
    public async Task Districts_OfTheProvince_AreSorted()
    {
        _locations.Districts = [new(3, "Üsküdar"), new(1, "Kadıköy"), new(2, "Beşiktaş"), new(4, "Çekmeköy")];

        var districts = await new ListDistrictsHandler(_locations).HandleAsync(new ListDistrictsQuery(34), CancellationToken.None);

        Assert.Equal(34, _locations.ReceivedProvinceId);
        Assert.Equal(["Beşiktaş", "Çekmeköy", "Kadıköy", "Üsküdar"], districts.Select(d => d.Name));
    }

    [Fact]
    public async Task UnknownProvince_Is404()
    {
        _locations.Districts = null;

        var exception = await Assert.ThrowsAsync<DomainException>(() =>
            new ListDistrictsHandler(_locations).HandleAsync(new ListDistrictsQuery(999), CancellationToken.None));

        Assert.Equal("location.province_not_found", exception.Code);
        Assert.Equal(DomainErrorKind.NotFound, exception.Kind);
    }
}
