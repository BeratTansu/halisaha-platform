using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>İl/ilçe listesi hataları (Dilim 12).</summary>
public static class LocationErrors
{
    public static DomainException ProvinceNotFound() =>
        DomainException.NotFound("location.province_not_found", "The province does not exist.");
}
