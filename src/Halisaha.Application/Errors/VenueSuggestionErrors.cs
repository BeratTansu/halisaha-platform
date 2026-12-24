using Halisaha.Domain.Common;
using Halisaha.Domain.Entities;

namespace Halisaha.Application.Errors;

/// <summary>Saha önerisinin veritabanı gerektiren hataları (Dilim 36c); şekil kuralları <see cref="VenueSuggestion"/>'da.</summary>
public static class VenueSuggestionErrors
{
    public static DomainException NotFound() =>
        DomainException.NotFound("venue_suggestion.not_found", "The suggestion does not exist.");

    public static DomainException AlreadyListed() =>
        DomainException.Conflict("venue_suggestion.already_listed", "The district already has a venue with this name.");

    public static DomainException AlreadySuggested() =>
        DomainException.Conflict("venue_suggestion.already_suggested", "You have already suggested this venue.");

    public static DomainException TooMany() =>
        DomainException.Conflict(
            "venue_suggestion.too_many", $"At most {VenueSuggestion.MaxPendingPerPlayer} suggestions can wait for a decision.");
}
