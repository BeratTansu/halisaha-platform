using System.Net;
using System.Net.Http.Json;
using Halisaha.Web.Api;
using Halisaha.Web.Device;

namespace Halisaha.Web.Session;

/// <summary>
/// Telefonda refresh token'ın yeri: işletim sisteminin şifreli deposu. Tarayıcıda yoktur, orada token'ı HttpOnly çerez taşır ve bu kod onu
/// hiç görmez. Kayıtlıysa oturum istekleri <c>/api/mobile/auth</c>'a gider.
/// </summary>
public interface IRefreshTokenVault
{
    /// <summary>Depo okunamıyorsa (ör. anahtarı değişmiş) da <c>null</c>: kişi yeniden giriş yapar.</summary>
    Task<string?> ReadAsync();

    Task WriteAsync(string refreshToken);

    Task ClearAsync();
}

/// <summary>Oturum isteklerinin adresi: sitede çerezli, telefonda gövdeli uçlar.</summary>
public static class AuthRoutes
{
    public static string Of(string action, IRefreshTokenVault? vault) => vault is null ? $"api/auth/{action}" : $"api/mobile/auth/{action}";
}

/// <summary>
/// Telefondaki yenileme. Uygulama tek süreç olduğu için sekmeler arası kilit gerekmez; aynı anda gelen istekleri
/// <see cref="SessionRefresher"/> zaten birleştirir. Yeni token, cevap uygulamaya verilmeden ÖNCE yazılır: eskisi artık tüketildi.
/// </summary>
/// <param name="http">Yetki başlığı eklemeyen istemci: yenileme isteği kendini yenilemeye çalışmasın.</param>
public sealed class DeviceRefreshCoordinator(HttpClient http, IRefreshTokenVault vault) : IRefreshCoordinator
{
    public static HttpClient CreateHttp(SiteAddress site, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(site);
        return new HttpClient(new ConnectionHandler(new HttpClientHandler(), timeout ?? TimeSpan.FromSeconds(20))) { BaseAddress = site.Base };
    }

    public async Task<(RefreshOutcome Outcome, AuthResponse? Response)> RefreshAsync()
    {
        if (await vault.ReadAsync() is not { } refreshToken)
        {
            return (RefreshOutcome.Rejected, null);
        }

        try
        {
            using var response = await http.PostAsJsonAsync(AuthRoutes.Of("refresh", vault), new { refreshToken }, ApiJson.Options);
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                await vault.ClearAsync();
                return (RefreshOutcome.Rejected, null);
            }

            if (response.StatusCode != HttpStatusCode.OK
                || await response.Content.ReadFromJsonAsync<AuthResponse>(ApiJson.Options) is not { RefreshToken: { } next } session)
            {
                return (RefreshOutcome.Unavailable, null);
            }

            await vault.WriteAsync(next);
            return (RefreshOutcome.Refreshed, session);
        }
        catch (Exception exception) when (exception is HttpRequestException or System.Text.Json.JsonException)
        {
            // Ağ yok, zaman aşımı ya da araya giren bir sayfa (otel Wi-Fi'ı): oturum hakkında bir şey bilmiyoruz.
            return (RefreshOutcome.Unavailable, null);
        }
    }
}
