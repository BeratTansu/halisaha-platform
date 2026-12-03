namespace Halisaha.Infrastructure.Authentication.RefreshTokens;

/// <summary>
/// Oturum ayarları (Dilim 11, karar 2A: "Beni hatırla" kutusu yok, her oturum aynı süre). Gizli bir şey yok;
/// değer appsettings.json'da.
/// </summary>
public sealed class RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    public const int MinSessionLifetimeDays = 1;

    /// <summary>Canlıdaki bir yazım hatası yıllarca açık kalan oturum üretmesin.</summary>
    public const int MaxSessionLifetimeDays = 90;

    /// <summary>
    /// Girişten kaç gün sonra tekrar parola istenir. Gün (int): JwtOptions'taki dakika ile aynı gerekçe (TimeSpan
    /// config'de belirsiz okunur).
    /// </summary>
    public int SessionLifetimeDays { get; set; } = 30;
}
