using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>Müsaitlik hataları (Dilim 27). Biçim hataları <c>validation.failed</c>; bunlar durumla ilgili olanlar.</summary>
public static class AvailabilityErrors
{
    /// <summary>Oyuncu profili olmayan biri (admin) müsait olamaz: kimlik doğru, ama havuzun bir oyuncusu yok.</summary>
    public static DomainException ProfileRequired() =>
        DomainException.Conflict("availability.profile_required", "Only players can mark themselves available.");

    /// <summary>Uzatılacak bir müsaitlik yok (hiç olmadı ya da süresi doldu).</summary>
    public static DomainException NotFound() =>
        DomainException.NotFound("availability.not_found", "You are not marked as available.");
}
