using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>Günün dilimleri (Dilim 27): gündüz 06–17, akşam 17–21, gece 21–06; <c>Any</c> = "Fark etmez".</summary>
public enum AvailabilitySlot { Day = 1, Evening = 2, Night = 4, Any = 7 }

/// <summary>Müsaitlikte seçilen pozisyon; <c>Any</c> = "Fark etmez".</summary>
public enum PositionChoice { Goalkeeper = 1, Defender = 2, Midfielder = 4, Forward = 8, Any = 15 }

/// <summary>Kim görür: ilindeki organizatörler ya da yalnızca tanıdıklar (arkadaş + birlikte oynadıklar).</summary>
public enum AvailabilityVisibility { Everyone = 1, KnownOnly = 2 }

/// <summary><c>GET /api/me/availability</c>: önümüzdeki yedi günden seçili tarihler, dilimler, pozisyonlar, ilçeler, bitiş anı.</summary>
public sealed record MyAvailability(
    IReadOnlyList<DateOnly> Days,
    IReadOnlyList<AvailabilitySlot> Slots,
    IReadOnlyList<PositionChoice> Positions,
    IReadOnlyList<LocationOption> Districts,
    AvailabilityVisibility Visibility,
    bool Repeats,
    DateTimeOffset ExpiresAt);

/// <summary>Müsait değilsem (204) <c>Value</c> boş.</summary>
public sealed record MyAvailabilityState(MyAvailability? Value);

/// <summary>Formun gönderdiği.</summary>
public sealed record AvailabilityRequest(
    IReadOnlyList<DateOnly> Days,
    IReadOnlyList<AvailabilitySlot> Slots,
    IReadOnlyList<PositionChoice> Positions,
    IReadOnlyList<int> DistrictIds,
    AvailabilityVisibility Visibility,
    bool Repeats);

/// <summary>"Müsaitim" uçları (Dilim 27).</summary>
public sealed class AvailabilityClient(HttpClient http)
{
    public async Task<ApiResult<MyAvailabilityState>> GetAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync("api/me/availability", cancellationToken);
            if (response.StatusCode == System.Net.HttpStatusCode.NoContent)
            {
                return ApiResult<MyAvailabilityState>.Ok(new MyAvailabilityState(null));
            }

            if (!response.IsSuccessStatusCode)
            {
                return ApiResult<MyAvailabilityState>.Failed(await ApiError.ReadAsync(response, cancellationToken));
            }

            return ApiResult<MyAvailabilityState>.Ok(new MyAvailabilityState(
                await response.Content.ReadFromJsonAsync<MyAvailability>(ApiJson.Options, cancellationToken)));
        }
        catch (HttpRequestException)
        {
            return ApiResult<MyAvailabilityState>.NoConnection;
        }
    }

    public Task<ApiResult> SetAsync(AvailabilityRequest request, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync("api/me/availability", request, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> ExtendAsync(CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsync("api/me/availability/extend", null, ct), cancellationToken);

    public Task<ApiResult> ClearAsync(CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync("api/me/availability", ct), cancellationToken);
}
