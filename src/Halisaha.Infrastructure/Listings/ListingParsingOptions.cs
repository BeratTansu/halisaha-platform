namespace Halisaha.Infrastructure.Listings;

/// <summary>
/// İlan çözümleme ayarları (Dilim 19), bölüm <c>Ai</c>. Anahtar repoda DEĞİL (karar 19-2): geliştirmede user-secrets
/// (<c>dotnet user-secrets set "Ai:ApiKey" "…" --project src/Halisaha.Api</c>), canlıda <c>Ai__ApiKey</c> ortam değişkeni.
/// Anahtar yoksa özellik kapalıdır: uç 503 <c>ai.unavailable</c> döner, form elle doldurulur. Uygulama açılmaya devam eder.
/// </summary>
public sealed class ListingParsingOptions
{
    public const string SectionName = "Ai";

    public const string GroqProvider = "Groq";

    /// <summary>Yalnızca Development: gerçek model yerine kurallı taklit (e2e ve anahtarsız deneme). Başka ortamda açılış hatası.</summary>
    public const string FakeProvider = "Fake";

    /// <summary><c>Groq</c> (varsayılan) ya da <c>Fake</c>.</summary>
    public string Provider { get; set; } = GroqProvider;

    /// <summary>Sağlayıcının anahtarı. Boşsa özellik kapalı.</summary>
    public string? ApiKey { get; set; }

    /// <summary>OpenAI uyumlu uç (Groq: <c>https://api.groq.com/openai/v1/</c>).</summary>
    public string BaseUrl { get; set; } = "https://api.groq.com/openai/v1/";

    /// <summary>Model kimliği. Sağlayıcının model listesi değişir: güncel ad konsoldaki listeden; altın setle ölçülerek seçilir.</summary>
    public string Model { get; set; } = "llama-3.3-70b-versatile";

    /// <summary>Bu sürede cevap yoksa 503 (karar 19-10). Yeniden deneme yok.</summary>
    public int TimeoutSeconds { get; set; } = 8;

    /// <summary>Cevabın üst sınırı (karar 19-3): yedi alanlık JSON için bol, kaçak cevabı keser.</summary>
    public int MaxOutputTokens { get; set; } = 400;

    /// <summary>Bütün uygulamanın günde en fazla kaç ilan çözdüreceği (karar 19-3). Bedava katmanın kotasını korur.</summary>
    public int DailyLimit { get; set; } = 200;
}
