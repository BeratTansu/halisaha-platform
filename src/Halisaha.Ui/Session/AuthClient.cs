using System.Net;
using System.Net.Http.Json;
using Halisaha.Web.Api;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Session;

/// <summary>
/// Giriş ve kayıt (Dilim 12). Başarıda access token belleğe yazılır; refresh çerezini sunucu koyar, bu kod onu
/// görmez. Bu iki istek AuthorizingHandler'da yenilenmez: buradaki 401 "parola yanlış" demektir.
/// </summary>
/// <param name="vault">Telefonda refresh token'ın yeri; tarayıcıda yok.</param>
public sealed class AuthClient(HttpClient http, AccessTokenStore tokens, IRefreshTokenVault? vault = null)
{
    public Task<ApiResult> SignInAsync(string email, string password, CancellationToken cancellationToken = default) =>
        SendAsync(AuthRoutes.Of("login", vault), new { email = email.Trim(), password }, cancellationToken);

    public Task<ApiResult> SignUpAsync(SignUpForm form, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        return SendAsync(AuthRoutes.Of("register", vault), form.ToRequest(), cancellationToken);
    }

    /// <summary>Google düğmesi gösterilsin mi (Dilim 37); okunamazsa gösterilmez, e-postayla giriş yine çalışır.</summary>
    /// <remarks>Telefonda da gösterilmez: Google, uygulama içindeki sayfada girişe izin vermiyor.</remarks>
    public async Task<bool> IsGoogleEnabledAsync(CancellationToken cancellationToken = default) =>
        vault is null && (await ApiCall.ReadAsync<SignInOptions>(ct => http.GetAsync("api/auth/options", ct), cancellationToken)).Value?.Google == true;

    /// <summary>Google'dan dönen kişi; 15 dakika geçtiyse <c>null</c>.</summary>
    public async Task<GoogleTicket?> GoogleTicketAsync(CancellationToken cancellationToken = default) =>
        (await ApiCall.ReadAsync<GoogleTicket>(ct => http.GetAsync("api/auth/google/ticket", ct), cancellationToken)).Value;

    /// <summary>E-posta gönderilmez: sunucu onu Google'dan aldığı şifreli çerezden okur.</summary>
    public Task<ApiResult> RegisterWithGoogleAsync(SignUpForm form, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        return SendAsync(
            "api/auth/google/register",
            new { firstName = form.FirstName.Trim(), lastName = form.LastName.Trim(), preferredDistrictId = form.DistrictId, isAdult = form.IsAdult },
            cancellationToken);
    }

    public Task<ApiResult> LinkGoogleAsync(string password, CancellationToken cancellationToken = default) =>
        SendAsync("api/auth/google/link", new { password }, cancellationToken);

    /// <summary>
    /// Parolamı unuttum (Dilim 23a): sunucu her zaman 202 der; hesap var mı söylemez. Token'a dokunmaz. Adresi sayfa kırpar.
    /// </summary>
    public Task<ApiResult> RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default) =>
        PostAsync("api/auth/password/forgot", new { email }, HttpStatusCode.Accepted, cancellationToken);

    /// <summary>
    /// Maildeki bağlantıyla yeni parola (Dilim 23a). Başarıda (204) sunucu kullanıcının bütün oturumlarını kapatmıştır: bu
    /// sekmede açık bir oturum varsa onun token'ı da silinir, kişi yeni parolayla giriş yapar.
    /// </summary>
    public async Task<ApiResult> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken = default)
    {
        var result = await PostAsync("api/auth/password/reset", new { userId, token, newPassword }, HttpStatusCode.NoContent, cancellationToken);
        if (result.Succeeded)
        {
            tokens.Clear();
        }

        return result;
    }

    /// <summary>
    /// Çıkış: sunucu bu cihazın oturumunu iptal eder ve refresh çerezini siler (her zaman 204). Token yalnızca 204'te
    /// silinir. İstek gitmezse çerez tarayıcıda kalır; token'ı yine de silseydik sayfa yenilenince açılıştaki geri
    /// yükleme oturumu sessizce geri getirirdi: ortak bilgisayarda Ahmet çıktığını sanıp oturumu açık bırakırdı.
    /// </summary>
    public async Task<ApiResult> SignOutAsync(CancellationToken cancellationToken = default)
    {
        HttpResponseMessage response;
        try
        {
            response = vault is null
                ? await http.PostAsync(AuthRoutes.Of("logout", vault), content: null, cancellationToken)
                : await http.PostAsJsonAsync(
                    AuthRoutes.Of("logout", vault), new { refreshToken = await vault.ReadAsync() }, ApiJson.Options, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return ApiResult.NoConnection;
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                if (vault is not null)
                {
                    await vault.ClearAsync();
                }

                tokens.Clear();
                return ApiResult.Success;
            }

            return ApiResult.Failed(await ApiError.ReadAsync(response, cancellationToken));
        }
    }

    private async Task<ApiResult> PostAsync(string url, object body, HttpStatusCode success, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync(url, body, ApiJson.Options, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return ApiResult.NoConnection;
        }

        using (response)
        {
            return response.StatusCode == success
                ? ApiResult.Success
                : ApiResult.Failed(await ApiError.ReadAsync(response, cancellationToken));
        }
    }

    private async Task<ApiResult> SendAsync(string url, object body, CancellationToken cancellationToken)
    {
        HttpResponseMessage response;
        try
        {
            response = await http.PostAsJsonAsync(url, body, ApiJson.Options, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return ApiResult.NoConnection;
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.OK or HttpStatusCode.Created)
            {
                var auth = await response.Content.ReadFromJsonAsync<AuthResponse>(ApiJson.Options, cancellationToken);
                if (vault is not null && auth?.RefreshToken is { } refreshToken)
                {
                    await vault.WriteAsync(refreshToken);
                }

                tokens.Set(auth!);
                return ApiResult.Success;
            }

            return ApiResult.Failed(await ApiError.ReadAsync(response, cancellationToken));
        }
    }
}

internal sealed record SignInOptions(bool Google, bool PhoneAlerts = false);

/// <summary>Google'dan dönen kişi (Dilim 37). <see cref="NeedsPassword"/>: aynı e-postalı bir hesap var, parolası sorulur.</summary>
public sealed record GoogleTicket(string Email, string? FirstName, string? LastName, bool NeedsPassword);
