using System.Net;
using System.Net.Http.Json;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Halisaha.Api.Tests.Auth;

/// <summary>
/// <c>POST /api/auth/password/forgot</c> uçtan uca (Dilim 23a, Karar 29): cevap hesap olsa da olmasa da aynı (202, gövdesiz);
/// hesap varsa sıfırlama bağlantısı arka planda maille gider; aynı adrese dakikada bir mail; IP başına kota.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ForgotPasswordEndpointTests(ApiFixture fixture)
{
    private readonly HttpClient _client = fixture.Factory.CreateClient();

    private RecordingEmailTransport Mailbox => fixture.Factory.Services.GetRequiredService<RecordingEmailTransport>();

    private Task<HttpResponseMessage> ForgotAsync(string email, HttpClient? client = null) =>
        (client ?? _client).PostAsJsonAsync("/api/auth/password/forgot", new { email });

    [Fact]
    public async Task KnownAddress_Is202_AndMertGetsALinkToTheResetPage()
    {
        var (email, userId, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);

        var response = await ForgotAsync(email);

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        var mail = Assert.Single(await Mailbox.WaitForAsync(email));
        Assert.Equal("password-reset", mail.Kind);
        Assert.Contains($"https://halisaha.test/reset-password?user={userId:D}&token=", mail.TextBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task UnknownAddress_GetsExactlyTheSameAnswer_AndNoMailGoesAnywhere()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);
        var stranger = $"kimse.{Guid.NewGuid():N}@test.local";

        var known = await ForgotAsync(email);
        var unknown = await ForgotAsync(stranger);

        Assert.Equal(known.StatusCode, unknown.StatusCode);
        Assert.Equal(await known.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync()); // ikisi de boş
        Assert.Equal(known.Content.Headers.ContentType, unknown.Content.Headers.ContentType);
        Assert.True(await Mailbox.NothingArrivesAsync(stranger));
    }

    [Fact]
    public async Task TwoRequestsInAMinute_SendOneMail_ButBothAre202()
    {
        var (email, _, _) = await SessionCookies.RegisterAsync(_client, fixture.SeededDistrictId);

        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(email)).StatusCode);
        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync(email.ToUpperInvariant())).StatusCode);

        await Mailbox.WaitForAsync(email, count: 2); // ikincisini bekler, gelmez
        Assert.Single(Mailbox.SentTo(email));
    }

    [Theory]
    [InlineData("")]
    [InlineData("mert")]
    public async Task NotAnAddress_Is400(string email)
    {
        var response = await ForgotAsync(email);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("validation.failed", await response.Content.ReadAsStringAsync(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task NoSignInNeeded() // parolasını unutan kişi giriş yapamaz
    {
        using var anonymous = fixture.Factory.CreateClient();

        Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync($"{Guid.NewGuid():N}@test.local", anonymous)).StatusCode);
    }

    [Fact]
    public async Task TheIpQuota_StopsTheThirdRequest_WithItsOwnQuota()
    {
        await using var factory = fixture.CreateFactory(builder => builder.UseSetting("RateLimiting:PasswordReset:PermitLimit", "2"));
        using var client = factory.CreateClient();

        for (var i = 0; i < 2; i++)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await ForgotAsync($"{Guid.NewGuid():N}@test.local", client)).StatusCode);
        }

        var refused = await ForgotAsync($"{Guid.NewGuid():N}@test.local", client);
        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Contains("system.rate_limited", await refused.Content.ReadAsStringAsync(), StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SessionCookies.LoginAsync(client, $"{Guid.NewGuid():N}@test.local")).StatusCode); // giriş kotası ayrı
    }
}
