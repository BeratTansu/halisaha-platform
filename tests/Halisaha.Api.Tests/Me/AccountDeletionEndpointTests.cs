using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Halisaha.Api.Authentication;
using Halisaha.Api.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Me;

/// <summary>
/// Hesap silme uçtan uca (Dilim 17, K6–K10). Mert: Emre'nin geçmiş maçında oynadı (geldi), kendi açık maçı var (Emre
/// kadroda), Ahmet'in maçının kadrosunda, Can'ın maçına başvurmuş, Emre'nin ikinci maçına davetli.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class AccountDeletionEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;
    private Guid _mertId;
    private string _mert = null!, _emre = null!, _ahmet = null!, _can = null!;
    private Guid _played, _mine, _ahmets, _cans, _emres;

    public async Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        (_mertId, _mert) = await _scene.RegisterAsync("Mert", "Kaya");
        (_, _emre) = await _scene.RegisterAsync("Emre", "Demir");
        (_, _ahmet) = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        (_, _can) = await _scene.RegisterAsync("Can", "Öz");

        // Geçmiş: Emre'nin maçı, Mert geldi.
        _played = await _scene.CreateMatchAsync(_emre);
        await _scene.JoinAsync(_played, _emre, _mert);
        _scene.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{_played}/complete", _emre)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("PUT", $"/api/matches/{_played}/attendance", _emre,
            new { entries = new[] { new { playerId = _mertId, attendance = "Present" } } })).StatusCode);

        // Başlamamış açık maçlar.
        _mine = await _scene.CreateMatchAsync(_mert);
        await _scene.JoinAsync(_mine, _mert, _emre);
        _ahmets = await _scene.CreateMatchAsync(_ahmet);
        await _scene.JoinAsync(_ahmets, _ahmet, _mert);
        _cans = await _scene.CreateMatchAsync(_can);
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{_cans}/applications", _mert)).StatusCode);
        _emres = await _scene.CreateMatchAsync(_emre);
        Assert.Equal(HttpStatusCode.Created, (await _scene.SendAsync("POST", $"/api/matches/{_emres}/invitations", _emre, new { playerId = _mertId })).StatusCode);
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    [Fact]
    public async Task Preview_ListsWhatHappensNow_AndWhatStaysWithoutHisName()
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/deletion-preview", _mert));
        var preview = json.RootElement;

        var cancelled = Assert.Single(preview.GetProperty("cancelledMatches").EnumerateArray());
        Assert.Equal((_mine, 1), (cancelled.GetProperty("matchId").GetGuid(), cancelled.GetProperty("othersOnRoster").GetInt32()));
        Assert.StartsWith("Saha ", cancelled.GetProperty("venueName").GetString());
        Assert.Equal(_ahmets, Assert.Single(preview.GetProperty("leftMatches").EnumerateArray()).GetProperty("matchId").GetGuid());
        Assert.Equal((1, 1, 1),
            (preview.GetProperty("withdrawnApplications").GetInt32(), preview.GetProperty("declinedInvitations").GetInt32(), preview.GetProperty("playedMatches").GetInt32()));
    }

    [Fact]
    public async Task Delete_Is204_TheCookieIsDeleted_AndHeCanNoLongerSignIn()
    {
        var email = await EmailOfAsync(_mertId);

        var response = await DeleteAsync(_mert, "halisaha1");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var cookie = SessionCookies.RefreshCookie(response);
        Assert.True(cookie.Expires < DateTimeOffset.UtcNow);
        Assert.Equal(RefreshTokenCookie.Path, cookie.Path.Value);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SessionCookies.LoginAsync(_scene.Client, email, "halisaha1")).StatusCode);
    }

    [Fact]
    public async Task Delete_EndsEverySession()
    {
        var email = await EmailOfAsync(_mertId);
        var laptop = SessionCookies.RefreshCookie(await SessionCookies.LoginAsync(_scene.Client, email, "halisaha1")).Value.Value!;

        await DeleteAsync(_mert, "halisaha1");

        var refresh = new HttpRequestMessage(HttpMethod.Post, "/api/auth/refresh");
        refresh.Headers.Add("Cookie", $"{RefreshTokenCookie.Name}={laptop}");
        Assert.Equal(HttpStatusCode.Unauthorized, (await _scene.Client.SendAsync(refresh)).StatusCode);
    }

    [Fact]
    public async Task Delete_PersonalDataIsGone_TheRowStays()
    {
        await _scene.SendAsync("PUT", "/api/me/phone", _mert, new { phoneNumber = "0532 418 27 17", showOnRoster = true });

        await DeleteAsync(_mert, "halisaha1");

        var row = await fixture.QueryAsync(context => context.Users.Where(u => u.Id == _mertId)
            .Select(u => new { u.FirstName, u.LastName, u.ShortName, u.Email, u.PhoneNumber, u.PasswordHash }).SingleAsync());
        Assert.Equal(("Silinmiş oyuncu", "", "Silinmiş oyuncu"), (row.FirstName, row.LastName, row.ShortName));
        Assert.Equal($"deleted-{_mertId:N}@invalid", row.Email);
        Assert.Null(row.PhoneNumber);
        Assert.Null(row.PasswordHash);
        var profile = await fixture.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == _mertId)
            .Select(p => new { p.Code, p.DeletedAt }).SingleAsync());
        Assert.Null(profile.Code);
        Assert.Equal(_scene.Clock.GetUtcNow(), profile.DeletedAt);
    }

    [Fact]
    public async Task Delete_HisMatchIsCancelled_HisSpotIsFree_RequestsAreClosed()
    {
        await DeleteAsync(_mert, "halisaha1");

        Assert.Equal("Cancelled", await StateAsync(_mine, _emre));
        Assert.Equal(["Ahmet Y."], await NamesAsync(_ahmets, _ahmet)); // Mert'in yeri boşaldı, "Silinmiş oyuncu" yer tutmuyor
        using var cans = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{_cans}/requests", _can));
        Assert.Empty(cans.RootElement.EnumerateArray());
        var statuses = await fixture.QueryAsync(context => context.MatchRequests.Where(r => r.PlayerId == _mertId)
            .OrderBy(r => r.Type).Select(r => r.Status.ToString()).ToListAsync());
        Assert.Contains("Withdrawn", statuses);
        Assert.Contains("Rejected", statuses);
    }

    [Fact]
    public async Task Delete_ThePastStays_AsSilinmisOyuncu_AndHeIsNoLongerATeammate()
    {
        using (var before = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/teammates", _emre)))
        {
            Assert.Contains("Mert K.", before.RootElement.EnumerateArray().Select(t => t.GetProperty("displayName").GetString()));
        }

        await DeleteAsync(_mert, "halisaha1");

        Assert.Contains("Silinmiş oyuncu", await NamesAsync(_played, _emre));
        using var after = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/teammates", _emre));
        Assert.DoesNotContain(after.RootElement.EnumerateArray(), t => t.GetProperty("displayName").GetString() == "Silinmiş oyuncu");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{_emres}/invitations", _emre, new { playerId = _mertId }),
            HttpStatusCode.Forbidden, "invitation.not_teammate");
    }

    [Fact]
    public async Task HisStillValidAccessToken_CannotOpenOrApply()
    {
        await DeleteAsync(_mert, "halisaha1");

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("POST", $"/api/matches/{_emres}/applications", _mert),
            HttpStatusCode.Forbidden, "match.player_profile_required");
        await MatchScenario.AssertProblemAsync(await DeleteAsync(_mert, "halisaha1"), HttpStatusCode.Forbidden, "profile.required");
    }

    [Fact]
    public async Task TheSameEmail_CanRegisterAgain_AsANewAccount()
    {
        var email = await EmailOfAsync(_mertId);
        await DeleteAsync(_mert, "halisaha1");

        var again = await _scene.Client.PostAsJsonAsync("/api/auth/register", new
        {
            email, password = "halisaha1", firstName = "Mert", lastName = "Kaya", preferredPosition = "Forward", skillLevel = 3,
            preferredDistrictId = fixture.SeededDistrictId,
            isAdult = true,
        });

        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(again);
        Assert.NotEqual(_mertId, json.RootElement.GetProperty("userId").GetGuid());
    }

    [Fact]
    public async Task WrongPassword_Is400_AndNothingHappens()
    {
        await MatchScenario.AssertProblemAsync(await DeleteAsync(_mert, "yanlisparola9"), HttpStatusCode.BadRequest, "auth.wrong_password");

        Assert.Equal("Open", await StateAsync(_mine, _emre));
        Assert.Equal(HttpStatusCode.OK, (await _scene.SendAsync("GET", "/api/me/deletion-preview", _mert)).StatusCode);
    }

    [Fact]
    public async Task NoPlayerProfile_Is403_ForBoth() // admin
    {
        await fixture.QueryAsync(context => context.PlayerProfiles.Where(p => p.UserId == _mertId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.DeletedAt, DateTimeOffset.UtcNow)));

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", "/api/me/deletion-preview", _mert), HttpStatusCode.Forbidden, "profile.required");
        await MatchScenario.AssertProblemAsync(await DeleteAsync(_mert, "halisaha1"), HttpStatusCode.Forbidden, "profile.required");
    }

    [Fact]
    public async Task Anonymous_Is401() =>
        await MatchScenario.AssertProblemAsync(await DeleteAsync(null, "halisaha1"), HttpStatusCode.Unauthorized, "auth.unauthenticated");

    private Task<HttpResponseMessage> DeleteAsync(string? token, string password) =>
        _scene.SendAsync("POST", "/api/me/deletion", token, new { password });

    private Task<string> EmailOfAsync(Guid userId) =>
        fixture.QueryAsync(context => context.Users.Where(u => u.Id == userId).Select(u => u.Email!).SingleAsync());

    private async Task<string?> StateAsync(Guid matchId, string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}", token));
        return json.RootElement.GetProperty("state").GetString();
    }

    private async Task<List<string?>> NamesAsync(Guid matchId, string token)
    {
        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", $"/api/matches/{matchId}/roster", token));
        return [.. json.RootElement.GetProperty("players").EnumerateArray().Select(p => p.GetProperty("displayName").GetString())];
    }
}
