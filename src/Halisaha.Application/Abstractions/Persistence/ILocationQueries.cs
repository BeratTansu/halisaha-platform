using Halisaha.Application.Queries.Locations;

namespace Halisaha.Application.Abstractions.Persistence;

/// <summary>İl/ilçe okuma sorguları: ilçe var mı (Register) ve seçim listeleri (Dilim 12, kayıt ekranı).</summary>
public interface ILocationQueries
{
    /// <summary>
    /// Register'da transaction açılmadan önce çağrılır. İlçeler silinmediği için kontrol ile insert arasında
    /// yarış riski yoktur.
    /// </summary>
    Task<bool> DistrictExistsAsync(int districtId, CancellationToken cancellationToken);

    /// <summary>Bütün iller, sırasız (sıralama handler'da, Türkçe alfabeyle).</summary>
    Task<IReadOnlyList<LocationOption>> ListProvincesAsync(CancellationToken cancellationToken);

    /// <summary>İlin ilçeleri, sırasız; il yoksa <c>null</c> (ilçesi olmayan il ile olmayan il ayrılır).</summary>
    Task<IReadOnlyList<LocationOption>?> ListDistrictsAsync(int provinceId, CancellationToken cancellationToken);

    /// <summary>Verilen ilçelerden var olanlar, illeriyle (Dilim 27); olmayan Id listede yoktur. Sırasız.</summary>
    Task<IReadOnlyList<DistrictInfo>> GetDistrictsAsync(IReadOnlyCollection<int> districtIds, CancellationToken cancellationToken);
}
