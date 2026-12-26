using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>İl ya da ilçe: API'nin Türkçe sırayla döndürdüğü liste elemanı.</summary>
public sealed record LocationOption(int Id, string Name);

/// <summary>İl ve ilçe listeleri (Dilim 12, commit 1'deki anonim endpoint'ler). Hata ya da ağ yoksa null.</summary>
public sealed class LocationClient(HttpClient http)
{
    public Task<IReadOnlyList<LocationOption>?> ProvincesAsync(CancellationToken cancellationToken = default) =>
        GetAsync("api/locations/provinces", cancellationToken);

    public Task<IReadOnlyList<LocationOption>?> DistrictsAsync(int provinceId, CancellationToken cancellationToken = default) =>
        GetAsync($"api/locations/provinces/{provinceId}/districts", cancellationToken);

    private async Task<IReadOnlyList<LocationOption>?> GetAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            using var response = await http.GetAsync(url, cancellationToken);
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<List<LocationOption>>(ApiJson.Options, cancellationToken)
                : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }
}
