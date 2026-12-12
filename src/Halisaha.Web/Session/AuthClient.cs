using System.Net;
using System.Net.Http.Json;
using Halisaha.Web.Api;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Session;

/// <summary>
/// Giriş ve kayıt (Dilim 12). Başarıda access token belleğe yazılır; refresh çerezini sunucu koyar, bu kod onu
/// görmez. Bu iki istek AuthorizingHandler'da yenilenmez: buradaki 401 "parola yanlış" demektir.
/// </summary>
public sealed class AuthClient(HttpClient http, AccessTokenStore tokens)
{
    public Task<ApiResult> SignInAsync(string email, string password, CancellationToken cancellationToken = default) =>
        SendAsync("api/auth/login", new { email = email.Trim(), password }, cancellationToken);

    public Task<ApiResult> SignUpAsync(SignUpForm form, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(form);
        return SendAsync("api/auth/register", form.ToRequest(), cancellationToken);
    }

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
            response = await http.PostAsync("api/auth/logout", content: null, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return ApiResult.NoConnection;
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.NoContent)
            {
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
                tokens.Set(auth!);
                return ApiResult.Success;
            }

            return ApiResult.Failed(await ApiError.ReadAsync(response, cancellationToken));
        }
    }
}
