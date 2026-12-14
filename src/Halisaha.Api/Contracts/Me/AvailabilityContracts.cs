using Halisaha.Application.Commands.Availability;
using Halisaha.Application.Queries.Availability;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Me;

/// <summary>
/// <c>PUT /api/me/availability</c> gövdesi (Dilim 27): <c>{ days: ["2026-12-17"], slots: ["Evening"], positions: ["Goalkeeper"],
/// districtIds: [34023], visibility: "Everyone", repeats: false }</c>. Dilimler <c>Day | Evening | Night | Any</c>, pozisyonlar
/// <c>Goalkeeper | Defender | Midfielder | Forward | Any</c>, görünürlük <c>Everyone | KnownOnly</c>.
/// </summary>
public sealed record SetAvailabilityRequest(
    IReadOnlyList<DateOnly>? Days,
    IReadOnlyList<AvailabilitySlots>? Slots,
    IReadOnlyList<PositionSet>? Positions,
    IReadOnlyList<int>? DistrictIds,
    AvailabilityVisibility? Visibility,
    bool? Repeats)
{
    public SetAvailabilityCommand ToCommand(Guid actorId) => new(actorId, Days, Slots, Positions, DistrictIds, Visibility, Repeats);

    // Zaman ve konum kişi verisi: log'a yalnızca sayılar.
    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append($"Days = {Days?.Count}, Districts = {DistrictIds?.Count}, Repeats = {Repeats}");
        return true;
    }
}

/// <summary>Bir ilçe, adıyla.</summary>
public sealed record AvailabilityDistrictResponse(int Id, string Name);

/// <summary>
/// <c>GET /api/me/availability</c> cevabı: önümüzdeki yedi günden seçili tarihler, dilimler, pozisyonlar, ilçeler, görünürlük, tekrar
/// ve bitiş anı (UTC). Yalnızca sahibine; organizatöre bu bilgilerin hiçbiri gitmez (D4).
/// </summary>
public sealed record AvailabilityResponse(
    IReadOnlyList<DateOnly> Days,
    IReadOnlyList<AvailabilitySlots> Slots,
    IReadOnlyList<PositionSet> Positions,
    IReadOnlyList<AvailabilityDistrictResponse> Districts,
    AvailabilityVisibility Visibility,
    bool Repeats,
    DateTimeOffset ExpiresAt)
{
    public static AvailabilityResponse From(AvailabilityResult result) => new(
        result.Days,
        result.Slots,
        result.Positions,
        [.. result.Districts.Select(d => new AvailabilityDistrictResponse(d.Id, d.Name))],
        result.Visibility,
        result.Repeats,
        result.ExpiresAt);
}
