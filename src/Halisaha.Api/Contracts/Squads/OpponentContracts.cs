using Halisaha.Application.Commands.Opponents;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Squads;

/// <summary>"Sahamız yok" ilanı: gün (<c>2026-12-31</c>), günün parçası (Day, Evening, Night, Any), kaça kaç.</summary>
public sealed record SquadAdRequest(DateOnly? Day, AvailabilitySlots? Slot, int? TeamSize, Tempo? Tempo = null);

/// <summary>
/// Teklif. Hedef tam biri: <c>adId</c>, <c>matchId</c> (sahası hazır maç), <c>code</c> (teklif bağlantısı) ya da <c>toSquadId</c> (daha önce
/// oynanan takım). <c>matchId</c>'de saha, saat ve kaça kaç okunmaz: o maçınkidir.
/// </summary>
public sealed record OfferRequest(
    Guid? AdId = null, Guid? MatchId = null, Guid? Code = null, Guid? ToSquadId = null,
    int? VenueId = null, DateTimeOffset? StartsAt = null, int? TeamSize = null, int? PricePerPlayer = null, Tempo? Tempo = null)
{
    public OfferTarget ToTarget() => new(AdId, MatchId, Code, ToSquadId);

    public OfferInput ToInput() => new(VenueId, StartsAt, TeamSize, PricePerPlayer, Tempo);
}

public sealed record CounterOfferRequest(int? VenueId, DateTimeOffset? StartsAt, int? TeamSize, int? PricePerPlayer = null, Tempo? Tempo = null);

/// <summary>Kabul edilen teklifin bizdeki maçı.</summary>
public sealed record OfferAcceptedResponse(Guid MatchId);

public sealed record OfferCodeResponse(Guid Code);

public sealed record SeekOpponentRequest(bool Enabled);

public sealed record MatchChangeRequest(int? VenueId, DateTimeOffset? StartsAt);
