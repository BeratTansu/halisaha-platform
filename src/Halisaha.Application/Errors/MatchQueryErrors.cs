using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>Maç okuma hataları.</summary>
public static class MatchQueryErrors
{
    /// <summary>URL'deki maç yok (404).</summary>
    public static DomainException NotFound() =>
        DomainException.NotFound("match.not_found", "The match does not exist.");
}
