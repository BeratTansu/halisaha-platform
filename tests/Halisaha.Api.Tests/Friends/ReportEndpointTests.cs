using System.Net;
using System.Net.Http.Json;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Friends;

/// <summary>
/// Dilim 26 (A8, B6, B7): bildir uçtan uca. Bildirim aynı anda engel; yalnızca tanıdığın biri (arkadaş, sana istek atan, son 30
/// günde aynı maçta olduğun); bildirilen hiçbir şey öğrenmez; admin listede görür ve incelendi işaretler.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class ReportEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private Task<HttpResponseMessage> ReportAsync(string token, Guid userId, string reason = "Harassment", string? note = null) =>
        _scene.SendAsync("POST", "/api/reports", token, new { userId, reason, note });

    private async Task<string> AdminTokenAsync()
    {
        var email = $"admin-{Guid.NewGuid():N}@test.local";
        var (adminId, _) = await RegisterWithEmailAsync(email);
        await fixture.MakeAdminAsync(adminId);
        var login = await _scene.Client.PostAsJsonAsync("/api/auth/login", new { email, password = "halisaha1" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(login);
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }

    private async Task<(Guid, string)> RegisterWithEmailAsync(string email)
    {
        var me = await _scene.RegisterAsync("Ayşe", "Admin");
        // Kayıt rastgele e-postayla yapılır; admin için bilinen e-posta yazılır (yalnızca test).
        await _scene.QueryAsync(async context =>
        {
            var user = context.Users.Single(u => u.Id == me.UserId);
            user.Email = email;
            user.NormalizedEmail = email.ToUpperInvariant();
            return await context.SaveChangesAsync();
        });
        return (me.UserId, me.Token);
    }

    [Fact]
    public async Task ReportingAFriend_BlocksSilently_AndReachesTheAdmin()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        var mertsNotifications = (await _scene.NotificationTypesAsync(mert.Token)).Count;

        Assert.Equal(HttpStatusCode.NoContent, (await ReportAsync(ahmet.Token, mert.UserId, "Harassment", "  Maçtan sonra hakaret etti. ")).StatusCode);

        Assert.Empty(await _scene.FriendIdsAsync(ahmet.Token));
        using (var blocks = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/blocks", ahmet.Token)))
        {
            Assert.Equal(mert.UserId, Assert.Single(blocks.RootElement.EnumerateArray()).GetProperty("userId").GetGuid());
        }

        Assert.Equal(mertsNotifications, (await _scene.NotificationTypesAsync(mert.Token)).Count);
        await MatchScenario.AssertProblemAsync(await ReportAsync(ahmet.Token, mert.UserId), HttpStatusCode.Conflict, "report.already_open");

        var admin = await AdminTokenAsync();
        Guid reportId;
        using (var list = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/admin/reports?status=open", admin)))
        {
            var report = list.RootElement.EnumerateArray().Single(r => r.GetProperty("reportedId").GetGuid() == mert.UserId);
            Assert.Equal(("Ahmet Yılmaz", "Mert Kaya", "Harassment", "Maçtan sonra hakaret etti."),
                (report.GetProperty("reporterName").GetString(), report.GetProperty("reportedName").GetString(),
                 report.GetProperty("reason").GetString(), report.GetProperty("note").GetString()));
            reportId = report.GetProperty("id").GetGuid();
        }

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/admin/reports/{reportId}/review", admin)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/admin/reports/{reportId}/review", admin)).StatusCode);
        using (var open = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/admin/reports?status=open", admin)))
        {
            Assert.DoesNotContain(open.RootElement.EnumerateArray(), r => r.GetProperty("id").GetGuid() == reportId);
        }

        using var all = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/admin/reports", admin));
        Assert.Contains(all.RootElement.EnumerateArray(), r => r.GetProperty("id").GetGuid() == reportId);
        // İncelenince aynı kişiyi yeniden bildirmek mümkün (yeni olay).
        Assert.Equal(HttpStatusCode.NoContent, (await ReportAsync(ahmet.Token, mert.UserId, "Other")).StatusCode);
    }

    [Fact]
    public async Task OnlySomeoneYouKnow_CanBeReported()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        var emre = await _scene.RegisterAsync("Emre", "Demir");

        await MatchScenario.AssertProblemAsync(await ReportAsync(ahmet.Token, mert.UserId), HttpStatusCode.Forbidden, "report.not_allowed");

        // Mert Ahmet'e istek attı: Ahmet Mert'i bildirebilir, Mert Ahmet'i bildiremez.
        await _scene.SendFriendRequestAsync(mert.Token, ahmet.Token);
        await MatchScenario.AssertProblemAsync(await ReportAsync(mert.Token, ahmet.UserId), HttpStatusCode.Forbidden, "report.not_allowed");
        Assert.Equal(HttpStatusCode.NoContent, (await ReportAsync(ahmet.Token, mert.UserId, "FakeAccount")).StatusCode);

        // Aynı maçın kadrosu (son 30 gün).
        var matchId = await _scene.CreateMatchAsync(ahmet.Token);
        await _scene.JoinAsync(matchId, ahmet.Token, emre.Token);
        Assert.Equal(HttpStatusCode.NoContent, (await ReportAsync(emre.Token, ahmet.UserId, "NoShow")).StatusCode);
    }

    [Fact]
    public async Task Errors_Self_LongNote_BadReason_Unknown()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");
        var mert = await _scene.RegisterAsync("Mert", "Kaya");
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);

        await MatchScenario.AssertProblemAsync(await ReportAsync(ahmet.Token, ahmet.UserId), HttpStatusCode.BadRequest, "report.self");
        await MatchScenario.AssertProblemAsync(await ReportAsync(ahmet.Token, mert.UserId, "Other", new string('x', 281)), HttpStatusCode.BadRequest, "report.note_too_long");
        Assert.Equal(HttpStatusCode.BadRequest, (await ReportAsync(ahmet.Token, mert.UserId, "Annoying")).StatusCode);
        await MatchScenario.AssertProblemAsync(await ReportAsync(ahmet.Token, Guid.NewGuid()), HttpStatusCode.NotFound, "player.not_found");
        Assert.Contains(mert.UserId, await _scene.FriendIdsAsync(ahmet.Token)); // reddedilen bildirim engellemez
    }

    [Fact]
    public async Task AdminEndpoints_AreForAdminsOnly()
    {
        var ahmet = await _scene.RegisterAsync("Ahmet", "Yılmaz");

        Assert.Equal(HttpStatusCode.Forbidden, (await _scene.SendAsync("GET", "/api/admin/reports", ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _scene.SendAsync("POST", $"/api/admin/reports/{Guid.NewGuid()}/review", ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await _scene.SendAsync("GET", "/api/admin/reports", null)).StatusCode);
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/admin/reports/{Guid.NewGuid()}/review", await AdminTokenAsync()), HttpStatusCode.NotFound, "report.not_found");
    }
}
