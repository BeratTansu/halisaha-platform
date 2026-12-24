using Halisaha.Api.Contracts.Me;
using Halisaha.Application.Queries.Venues;
using Halisaha.Domain.Enums;

namespace Halisaha.Api.Contracts.Venues;

/// <summary><c>POST /api/venue-suggestions</c>: <c>name</c> (en çok 100), <c>districtId</c>, isteğe bağlı <c>note</c> (en çok 250: nerede?).</summary>
public sealed record SuggestVenueRequest(string? Name, int DistrictId, string? Note);

public sealed record VenueSuggestionCreatedResponse(Guid Id);

/// <summary>Oyuncunun kendi önerisi ve durumu: Pending | Approved | AlreadyListed | NotVerified.</summary>
public sealed record MyVenueSuggestionResponse(
    Guid Id, string Name, LocationResponse District, LocationResponse Province, string? Note, VenueSuggestionStatus Status, DateTimeOffset CreatedAt)
{
    public static MyVenueSuggestionResponse From(VenueSuggestionResult s) => new(
        s.Id, s.Name, new LocationResponse(s.District.Id, s.District.Name), new LocationResponse(s.Province.Id, s.Province.Name), s.Note, s.Status,
        s.CreatedAt);
}

/// <summary>Yönetici için: öneren tam adıyla (hesabını sildiyse <c>null</c>).</summary>
public sealed record AdminVenueSuggestionResponse(
    Guid Id, string Name, LocationResponse District, LocationResponse Province, string? Note, VenueSuggestionStatus Status, DateTimeOffset CreatedAt,
    DateTimeOffset? DecidedAt, int? VenueId, Guid? SuggestedById, string? SuggestedByName)
{
    public static AdminVenueSuggestionResponse From(VenueSuggestionResult s) => new(
        s.Id, s.Name, new LocationResponse(s.District.Id, s.District.Name), new LocationResponse(s.Province.Id, s.Province.Name), s.Note, s.Status,
        s.CreatedAt, s.DecidedAt, s.VenueId, s.SuggestedById, s.SuggestedByName);
}

/// <summary><c>{ reason }</c>: AlreadyListed ya da NotVerified.</summary>
public sealed record DeclineVenueSuggestionRequest(VenueSuggestionStatus Reason);
