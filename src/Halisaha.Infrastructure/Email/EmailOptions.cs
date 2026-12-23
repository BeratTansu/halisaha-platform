namespace Halisaha.Infrastructure.Email;

/// <summary>
/// E-posta ayarları (Dilim 23a). Gizli olanlar (SMTP kullanıcı adı ve parolası) repoda değil: Development'ta gerekmez
/// (Mailpit), canlıda <c>Email__Smtp__Username</c> / <c>Email__Smtp__Password</c> ortam değişkenleri. Uygulama açılırken
/// doğrulanır: eksik ayarla açılmaz, çünkü "şifremi unuttum" sessizce hiç mail göndermeyen bir uç olurdu.
/// </summary>
public sealed class EmailOptions
{
    public const string SectionName = "Email";

    /// <summary>
    /// Maildeki bağlantıların kökü (uygulamanın kullanıcıya açık adresi), ör. <c>https://localhost:7219</c>. İstekteki Host
    /// başlığından alınmaz: saldırgan Host'u değiştirip sıfırlama bağlantısını kendi sitesine yönlendirebilirdi.
    /// </summary>
    public string PublicBaseUrl { get; set; } = string.Empty;

    /// <summary>Gönderen adres. Canlıda sağlayıcıda doğrulanmış bir adres olmalı (yoksa mail gereksize düşer ya da reddedilir).</summary>
    public string FromAddress { get; set; } = string.Empty;

    public string FromName { get; set; } = ProductName.Value;

    /// <summary>
    /// Destek ve itiraz adresi (Dilim 26 Parti 2): askı mailinde ve askıdaki hesabın giriş ekranında (V2 A) görünür. Kişilerin yazacağı,
    /// okunan bir adres olmalı (FromAddress "no-reply" olabilir). Canlıda <c>Email__SupportAddress</c>.
    /// </summary>
    public string SupportAddress { get; set; } = string.Empty;

    public SmtpOptions Smtp { get; set; } = new();
}

public sealed class SmtpOptions
{
    public const string StartTls = "StartTls";
    public const string SslOnConnect = "SslOnConnect";
    public const string None = "None";

    public string Host { get; set; } = string.Empty;

    public int Port { get; set; } = 587;

    /// <summary>
    /// <see cref="StartTls"/> (587), <see cref="SslOnConnect"/> (465) ya da <see cref="None"/>. None yalnızca Development'ta
    /// (Mailpit): parola ve sıfırlama bağlantısı ağda düz metin giderdi.
    /// </summary>
    public string Security { get; set; } = StartTls;

    public string? Username { get; set; }

    public string? Password { get; set; }

    public int TimeoutSeconds { get; set; } = 15;
}
