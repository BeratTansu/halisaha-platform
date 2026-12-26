using System.Net.Http.Json;

namespace Halisaha.Web.Api;

public enum VenueCover
{
    Open = 1,
    Covered = 2,
    Both = 3,
}

/// <summary>Saha özellikleri (Dilim 36c). Boş alan "bilinmiyor": ekranda hiç yazılmaz.</summary>
public sealed record VenueFeatures(VenueCover? Cover = null, IReadOnlyList<int>? TeamSizes = null, bool? HasShower = null, bool? HasParking = null);

public enum VenueSuggestionStatus
{
    Pending = 1,
    Approved = 2,
    AlreadyListed = 3,
    NotVerified = 4,
}

/// <summary>Kendi saha önerim ve durumu.</summary>
public sealed record MyVenueSuggestion(
    Guid Id, string Name, LocationOption District, LocationOption Province, string? Note, VenueSuggestionStatus Status, DateTimeOffset CreatedAt);

/// <summary>"Saham listede yok" (Dilim 36c).</summary>
public sealed class VenueClient(HttpClient http)
{
    public Task<ApiResult> SuggestAsync(string name, int districtId, string? note, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PostAsJsonAsync("api/venue-suggestions", new { name, districtId, note }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult<List<MyVenueSuggestion>>> MySuggestionsAsync(CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<List<MyVenueSuggestion>>(ct => http.GetAsync("api/me/venue-suggestions", ct), cancellationToken);
}
