using System.Net.Http.Json;
using Halisaha.Web.Forms;

namespace Halisaha.Web.Api;

/// <summary><c>GET /api/me</c> cevabının arayüzün kullandığı kısmı. Admin'in oyuncu profili yoktur (Profile null).</summary>
public sealed record Me(Guid UserId, string Email, string FirstName, string LastName, MeProfile? Profile);

public sealed record MeProfile(
    Position PreferredPosition,
    int SkillLevel,
    LocationOption District,
    LocationOption Province,
    string PlayerCode);

public sealed class MeClient(HttpClient http)
{
    /// <summary>Profil; API'ye ulaşılamaz ya da reddederse null (oturum düştüyse SessionWatcher girişe götürür).</summary>
    public async Task<Me?> GetAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await http.GetAsync("api/me", cancellationToken);
            return response.IsSuccessStatusCode
                ? await response.Content.ReadFromJsonAsync<Me>(ApiJson.Options, cancellationToken)
                : null;
        }
        catch (HttpRequestException)
        {
            return null;
        }
    }
}
