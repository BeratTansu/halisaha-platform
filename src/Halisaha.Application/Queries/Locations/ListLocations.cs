using System.Globalization;
using Halisaha.Application.Abstractions.Persistence;
using Halisaha.Application.Errors;

namespace Halisaha.Application.Queries.Locations;

/// <summary>Seçim listesinin bir satırı: il ya da ilçe.</summary>
public sealed record LocationOption(int Id, string Name);

/// <summary>Bir ilin ilçeleri.</summary>
public sealed record ListDistrictsQuery(int ProvinceId);

/// <summary>
/// Türkçe alfabe sırası (Dilim 12). Veritabanının sıralaması kurulumuna (collation) bağlıdır ve "Çorum"u, "İzmir"i
/// yanlış yere koyabilir; liste küçük (81 il, ilde en fazla ~40 ilçe), sıralama burada, tek yerde yapılır.
/// </summary>
internal static class TurkishOrder
{
    private static readonly StringComparer Comparer = StringComparer.Create(CultureInfo.GetCultureInfo("tr-TR"), ignoreCase: false);

    public static IReadOnlyList<LocationOption> Sort(IEnumerable<LocationOption> options) =>
        [.. options.OrderBy(o => o.Name, Comparer)];
}

/// <summary>
/// İller (Dilim 12, kayıt ekranı). Anonim: kayıt girişten önce yapılır. Seed verisi, kişisel veri yok.
/// </summary>
public sealed class ListProvincesHandler(ILocationQueries locations)
{
    public async Task<IReadOnlyList<LocationOption>> HandleAsync(CancellationToken cancellationToken) =>
        TurkishOrder.Sort(await locations.ListProvincesAsync(cancellationToken));
}

/// <summary>Bir ilin ilçeleri (Dilim 12). İl yoksa 404 <c>location.province_not_found</c>; boş liste değil.</summary>
public sealed class ListDistrictsHandler(ILocationQueries locations)
{
    public async Task<IReadOnlyList<LocationOption>> HandleAsync(ListDistrictsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var districts = await locations.ListDistrictsAsync(query.ProvinceId, cancellationToken)
            ?? throw LocationErrors.ProvinceNotFound();
        return TurkishOrder.Sort(districts);
    }
}
