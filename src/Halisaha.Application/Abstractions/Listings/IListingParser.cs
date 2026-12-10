namespace Halisaha.Application.Abstractions.Listings;

/// <summary>
/// İlan çözümleme (Dilim 19, karar 19-1): serbest metni alan alan ham değerlere çevirir. Yalnızca dil modelinin işi; her
/// değeri doğrulayan, sahayla eşleştiren ve kuralları uygulayan <c>ParseListingHandler</c>'dır. Uygulaması Infrastructure'da
/// (Groq); testlerde sahte. Metin buraya maskelenmiş gelir (karar 19-8): kimlik, telefon, e-posta ve ad taşımaz.
/// </summary>
public interface IListingParser
{
    /// <exception cref="ListingParserUnavailableException">Model yok, cevap vermedi, kota doldu ya da cevap okunamadı.</exception>
    Task<ListingExtraction> ParseAsync(ListingParseInput input, CancellationToken cancellationToken);
}

/// <summary>Modele gidenin tamamı: maskelenmiş metin ve göreli tarihler için bugünün tarihi (İstanbul).</summary>
public sealed record ListingParseInput(string MaskedText, DateOnly Today);

/// <summary>
/// Modelin ham cevabı: her alan bir değer ve ilandan birebir alıntı (karar 19-6). Bulunamayan alan <c>null</c>. Değerler
/// metin: tarih <c>yyyy-MM-dd</c>, saat <c>HH:mm</c>, tür <c>mixed</c>/<c>opponent</c>, sayılar rakamla. Hiçbirine
/// güvenilmez; handler hepsini yeniden okur ve kanıtı metinde arar.
/// </summary>
public sealed record ListingExtraction(
    ExtractedValue? Date = null,
    ExtractedValue? Time = null,
    ExtractedValue? Venue = null,
    ExtractedValue? Type = null,
    ExtractedValue? TeamSize = null,
    ExtractedValue? GuestCount = null,
    ExtractedValue? MissingCount = null);

public sealed record ExtractedValue(string? Value, string? Evidence);

/// <summary>Model şu an kullanılamıyor; handler bunu 503 <c>ai.unavailable</c>'a çevirir (karar 19-10).</summary>
public sealed class ListingParserUnavailableException : Exception
{
    public ListingParserUnavailableException()
    {
    }

    public ListingParserUnavailableException(string message) : base(message)
    {
    }

    public ListingParserUnavailableException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
