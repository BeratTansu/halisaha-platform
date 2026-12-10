namespace Halisaha.Infrastructure.Listings;

/// <summary>
/// İlan çözümleme ayarları (Dilim 19), bölüm <c>Ai</c>. Anahtar repoda DEĞİL (karar 19-2): geliştirmede user-secrets
/// (<c>dotnet user-secrets set "Ai:ApiKey" "…" --project src/Halisaha.Api</c>), canlıda <c>Ai__ApiKey</c> ortam değişkeni.
/// Anahtar yoksa özellik kapalıdır: uç 503 <c>ai.unavailable</c> döner, form elle doldurulur. Uygulama açılmaya devam eder.
/// </summary>
public sealed class ListingParsingOptions
{
    public const string SectionName = "Ai";

    /// <summary>Bütün uygulamanın günde en fazla kaç ilan çözdüreceği (karar 19-3). Bedava katmanın kotasını korur.</summary>
    public int DailyLimit { get; set; } = 200;
}
