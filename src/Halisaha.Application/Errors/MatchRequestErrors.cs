using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>İstek (başvuru) hatalarından veritabanı gerektirenler. Kim/ne zaman/ne kuralları domain'de (RequestPolicy).</summary>
public static class MatchRequestErrors
{
    /// <summary>URL'deki istek yok ya da URL'deki maça ait değil (404). İkisi ayırt edilmez: başka maçın isteği "yok"tur.</summary>
    public static DomainException NotFound() =>
        DomainException.NotFound("request.not_found", "The request does not exist.");
}
