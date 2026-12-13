using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using Halisaha.Api.Authentication;
using Microsoft.EntityFrameworkCore;
using Microsoft.Net.Http.Headers;

namespace Halisaha.Api.Tests.Fixtures;

/// <summary>
/// Oturum (Dilim 11) testlerinin ortak adımları: gerçek register/login, cevaptaki refresh çerezini okuma ve
/// veritabanında yalnızca özetin durduğunu kontrol etme. Çerez elle okunur ve elle gönderilir: test istemcisi
/// http üzerinden konuşur, Secure çerezi kendiliğinden geri göndermez; böylece neyin gittiği de açıkça görünür.
/// </summary>
public static class SessionCookies
{
    public const string Password = "halisaha1";

    public static async Task<(string Email, Guid UserId, HttpResponseMessage Response)> RegisterAsync(
        HttpClient client, int districtId)
    {
        var email = $"{Guid.NewGuid():N}@test.local";
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            password = Password,
            firstName = "Ahmet",
            lastName = "Yılmaz",
            preferredPosition = "Forward",
            skillLevel = 3,
            preferredDistrictId = districtId,
            isAdult = true,
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var userId = (await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("userId").GetGuid();
        return (email, userId, response);
    }

    public static Task<HttpResponseMessage> LoginAsync(HttpClient client, string email, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/login", new { email, password });

    /// <summary>Cevaptaki refresh çerezi; yoksa null.</summary>
    public static SetCookieHeaderValue? FindRefreshCookie(HttpResponseMessage response) =>
        response.Headers.TryGetValues(HeaderNames.SetCookie, out var values)
            ? SetCookieHeaderValue.ParseList(values.ToList()).SingleOrDefault(c => c.Name == RefreshTokenCookie.Name)
            : null;

    public static SetCookieHeaderValue RefreshCookie(HttpResponseMessage response) =>
        FindRefreshCookie(response) ?? throw new Xunit.Sdk.XunitException("The response sets no refresh cookie.");

    /// <summary>Bu değerin SHA-256 özeti kaç token satırında var. Düz değer veritabanında aranmaz: zaten yok.</summary>
    public static Task<int> CountStoredAsync(ApiFixture fixture, string token)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return fixture.QueryAsync(context => context.Database
            .SqlQuery<int>($"SELECT COUNT(*)::int AS \"Value\" FROM \"RefreshTokens\" WHERE \"TokenHash\" = {hash}")
            .SingleAsync());
    }

    public static Task<int> CountSessionsAsync(ApiFixture fixture, Guid userId) =>
        fixture.QueryAsync(context => context.Database
            .SqlQuery<int>($"SELECT COUNT(*)::int AS \"Value\" FROM \"RefreshTokenFamilies\" WHERE \"UserId\" = {userId}")
            .SingleAsync());
}
