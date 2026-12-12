using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;

namespace Halisaha.Infrastructure.Identity;

/// <summary>
/// Parola sıfırlama token'ı (Dilim 23a). Identity'nin <c>DataProtectorTokenProvider</c>'ıyla aynı fikir: token veritabanına
/// yazılmaz; içinde üretilme anı, kullanıcı, amaç ve kullanıcının güvenlik damgası (SecurityStamp) vardır ve uygulamanın
/// Data Protection anahtarıyla şifrelenip imzalanır. Farkı: "şimdi"yi <see cref="TimeProvider"/>'dan alır (Karar 7), böylece
/// 30 dakikalık süre testte ölçülebilir; hazır sağlayıcı sistem saatini doğrudan okuyor.
/// <list type="bullet">
/// <item><b>Tek kullanımlık:</b> parola sıfırlanınca Identity güvenlik damgasını yeniler; damgası eskiyen token geçersizdir.
/// Aynı nedenle parola değiştirme, hesap silme ve ikinci bir başarılı sıfırlama da eski bağlantıları geçersiz kılar.</item>
/// <item><b>Süre:</b> <see cref="Lifespan"/>. Mail metni de bu sabitten okur.</item>
/// <item><b>Bilinen sınır:</b> anahtar Data Protection'ın anahtar deposunda. Development'ta kullanıcının profilinde kalıcıdır;
/// canlıda kalıcı bir yere konmazsa (Dilim 23b) yeniden başlatma bekleyen bağlantıları geçersiz kılar.</item>
/// </list>
/// </summary>
internal sealed class PasswordResetTokenProvider(IDataProtectionProvider dataProtection, TimeProvider timeProvider)
    : IUserTwoFactorTokenProvider<ApplicationUser>
{
    public const string ProviderName = "HalisahaPasswordReset";

    public static readonly TimeSpan Lifespan = TimeSpan.FromMinutes(30);

    private readonly IDataProtector _protector = dataProtection.CreateProtector("Halisaha.Identity.PasswordReset");

    public async Task<string> GenerateAsync(string purpose, UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);

        using var stream = new MemoryStream();
        await using (var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true))
        {
            writer.Write(timeProvider.GetUtcNow().UtcTicks);
            writer.Write(user.Id.ToString("D"));
            writer.Write(purpose ?? string.Empty);
            writer.Write(await manager.GetSecurityStampAsync(user));
        }

        return WebEncoders.Base64UrlEncode(_protector.Protect(stream.ToArray()));
    }

    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentNullException.ThrowIfNull(user);

        byte[] payload;
        try
        {
            payload = _protector.Unprotect(WebEncoders.Base64UrlDecode(token ?? string.Empty));
        }
        catch (Exception exception) when (exception is CryptographicException or FormatException)
        {
            return false; // bozuk, kırpılmış ya da başka bir anahtarla üretilmiş
        }

        try
        {
            using var reader = new BinaryReader(new MemoryStream(payload), Encoding.UTF8);
            var createdAt = new DateTimeOffset(reader.ReadInt64(), TimeSpan.Zero);
            var userId = reader.ReadString();
            var tokenPurpose = reader.ReadString();
            var stamp = reader.ReadString();

            return timeProvider.GetUtcNow() < createdAt + Lifespan
                && userId == user.Id.ToString("D")
                && tokenPurpose == purpose
                && stamp == await manager.GetSecurityStampAsync(user);
        }
        catch (EndOfStreamException)
        {
            return false;
        }
    }

    /// <summary>İki adımlı girişte kullanılmaz; yalnızca parola sıfırlama sağlayıcısı olarak kayıtlı.</summary>
    public Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<ApplicationUser> manager, ApplicationUser user) =>
        Task.FromResult(false);
}
