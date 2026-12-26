using System.Net;
using System.Net.Http.Json;

namespace Halisaha.Web.Api;

/// <summary>Takım karnesi: galibiyet yalnızca iki takımın da onayladığı skorlardan.</summary>
public sealed record SquadRecord(int Played, int Won, int Drawn, int Lost);

public sealed record SquadLastResult(Guid MatchId, SquadBadge Opponent, int Us, int Them, DateTimeOffset StartsAt);

/// <summary>Rakip arayan takım: <see cref="AdId"/> doluysa sahası yok (gün ve parça), <see cref="MatchId"/> doluysa saha ve saat hazır.</summary>
public sealed record OpponentAd(
    Guid? AdId, Guid? MatchId, SquadBadge Squad, string DistrictName, DateOnly? Day, AvailabilitySlot? Slot, DateTimeOffset? StartsAt, string? VenueName,
    int TeamSize, Tempo? Tempo, int? PricePerPlayer, SquadRecord Record, bool IsMine);

public sealed record MySquadAd(Guid Id, DateOnly Day, AvailabilitySlot Slot, int TeamSize, Tempo? Tempo, DateTimeOffset ExpiresAt);

public sealed record SquadOffer(
    Guid Id, SquadBadge Other, SquadRecord Record, DateTimeOffset StartsAt, int VenueId, string VenueName, string DistrictName, int TeamSize,
    int? PricePerPlayer, Tempo? Tempo, DateTimeOffset ExpiresAt, int CommonPlayers, bool CanCounter, bool SentByMe);

public sealed record PastOpponent(SquadBadge Squad, DateTimeOffset LastPlayedAt, int? Us, int? Them, bool CanOffer);

public sealed record SquadBoard(
    SquadBadge Squad, Tempo? Tempo, Guid? OfferCode, IReadOnlyList<MySquadAd> Ads, IReadOnlyList<SquadOffer> Incoming, IReadOnlyList<SquadOffer> Outgoing,
    IReadOnlyList<PastOpponent> PastOpponents);

public sealed record OfferTarget(
    SquadBadge Squad, string DistrictName, int ProvinceId, SquadRecord Record, int MemberCount, int CommonPlayers, DateOnly? Day, AvailabilitySlot? Slot,
    DateTimeOffset? StartsAt, string? VenueName, int? TeamSize, Tempo? Tempo, int? PricePerPlayer);

public sealed record PairingChange(bool ByUs, int VenueId, string VenueName, DateTimeOffset StartsAt);

/// <param name="AcceptedAt">Cevap gelmezse skorun kendiliğinden kabul edileceği an.</param>
public sealed record PairingScore(int Us, int Them, bool ByUs, bool IsAgreed, DateTimeOffset? AcceptedAt);

public sealed record MatchPairing(
    Guid OpponentMatchId, SquadBadge Us, SquadBadge Them, string OrganizerName, string? OrganizerPhone, bool WeBook, bool VenueIsBooked, bool CanManage,
    PairingChange? Change, PairingScore? Score, bool CanWriteScore, bool IsOver);

/// <summary>Maçın rakibi ya da yok.</summary>
public sealed record CurrentPairing(MatchPairing? Pairing);

public sealed record OfferCreated(Guid Id);

public sealed record OfferAccepted(Guid MatchId);

public sealed record OfferCode(Guid Code);

/// <summary>Rakip bulma uçları (Karar 42, Paket 2).</summary>
public sealed class OpponentClient(HttpClient http)
{
    public Task<ApiResult<IReadOnlyList<OpponentAd>>> SearchAsync(int districtId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<IReadOnlyList<OpponentAd>>(ct => http.GetAsync($"api/opponents?districtId={districtId}", ct), cancellationToken);

    public Task<ApiResult<SquadBoard>> BoardAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<SquadBoard>(ct => http.GetAsync($"api/squads/{squadId}/opponents", ct), cancellationToken);

    public Task<ApiResult<OfferCreated>> PostAdAsync(
        Guid squadId, DateOnly? day, AvailabilitySlot slot, int teamSize, Tempo? tempo, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<OfferCreated>(
            ct => http.PostAsJsonAsync($"api/squads/{squadId}/ads", new { day, slot, teamSize, tempo }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> CloseAdAsync(Guid squadId, Guid adId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/squads/{squadId}/ads/{adId}", ct), cancellationToken);

    public Task<ApiResult<OfferCode>> RenewCodeAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<OfferCode>(ct => http.PostAsync($"api/squads/{squadId}/offer-code", null, ct), cancellationToken);

    public Task<ApiResult> CloseCodeAsync(Guid squadId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/squads/{squadId}/offer-code", ct), cancellationToken);

    /// <param name="target">"adId=…", "matchId=…", "code=…" ya da "toSquadId=…": teklifin gittiği yer.</param>
    public Task<ApiResult<OfferTarget>> TargetAsync(Guid squadId, string target, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<OfferTarget>(ct => http.GetAsync($"api/squads/{squadId}/offer-target?{target}", ct), cancellationToken);

    public Task<ApiResult<OfferCreated>> SendAsync(Guid squadId, object body, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<OfferCreated>(ct => http.PostAsJsonAsync($"api/squads/{squadId}/offers", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult<OfferCreated>> CounterAsync(Guid offerId, object body, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<OfferCreated>(ct => http.PostAsJsonAsync($"api/squad-offers/{offerId}/counter", body, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult<OfferAccepted>> AcceptAsync(Guid offerId, CancellationToken cancellationToken = default) =>
        ApiCall.ReadAsync<OfferAccepted>(ct => http.PostAsync($"api/squad-offers/{offerId}/accept", null, ct), cancellationToken);

    public Task<ApiResult> RejectAsync(Guid offerId, CancellationToken cancellationToken = default) => PostAsync($"api/squad-offers/{offerId}/reject", cancellationToken);

    public Task<ApiResult> WithdrawAsync(Guid offerId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/squad-offers/{offerId}", ct), cancellationToken);

    /// <summary>Maçın rakibi; platformda rakibi yoksa (204) boş.</summary>
    public async Task<ApiResult<CurrentPairing>> PairingAsync(Guid matchId, CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync($"api/matches/{matchId}/opponent", cancellationToken);
            return response.StatusCode == HttpStatusCode.NoContent
                ? ApiResult<CurrentPairing>.Ok(new CurrentPairing(null))
                : !response.IsSuccessStatusCode
                    ? ApiResult<CurrentPairing>.Failed(await ApiError.ReadAsync(response, cancellationToken))
                    : ApiResult<CurrentPairing>.Ok(new CurrentPairing(await response.Content.ReadFromJsonAsync<MatchPairing>(ApiJson.Options, cancellationToken)));
        }
        catch (HttpRequestException)
        {
            return ApiResult<CurrentPairing>.NoConnection;
        }
    }

    public Task<ApiResult> SeekAsync(Guid matchId, bool enabled, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/seeking-opponent", new { enabled }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> ConfirmVenueAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        PostAsync($"api/matches/{matchId}/venue-booked", cancellationToken);

    public Task<ApiResult> ProposeChangeAsync(Guid matchId, int venueId, DateTimeOffset startsAt, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.PutAsJsonAsync($"api/matches/{matchId}/change", new { venueId, startsAt }, ApiJson.Options, ct), cancellationToken);

    public Task<ApiResult> AcceptChangeAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        PostAsync($"api/matches/{matchId}/change/accept", cancellationToken);

    public Task<ApiResult> DropChangeAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        ApiCall.SendAsync(ct => http.DeleteAsync($"api/matches/{matchId}/change", ct), cancellationToken);

    public Task<ApiResult> ApproveScoreAsync(Guid matchId, CancellationToken cancellationToken = default) =>
        PostAsync($"api/matches/{matchId}/score/approve", cancellationToken);

    private Task<ApiResult> PostAsync(string url, CancellationToken cancellationToken) =>
        ApiCall.SendAsync(ct => http.PostAsync(url, null, ct), cancellationToken);
}
