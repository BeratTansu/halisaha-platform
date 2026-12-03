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
