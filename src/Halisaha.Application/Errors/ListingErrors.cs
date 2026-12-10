using Halisaha.Domain.Common;

namespace Halisaha.Application.Errors;

/// <summary>İlan çözümleme (Dilim 19).</summary>
public static class ListingErrors
{
    /// <summary>
    /// 503: model yok (anahtar verilmemiş), cevap vermedi, kotası ya da günlük tavanımız doldu. İstek doğru; form elle
    /// doldurulur (karar 19-10). Sebepler tek kodda: istemci hepsinde aynı şeyi söyler, ayrıntı sunucu log'unda.
    /// </summary>
    public static DomainException Unavailable() =>
        DomainException.Unavailable("ai.unavailable", "The listing could not be read right now. Fill in the form instead.");
}
