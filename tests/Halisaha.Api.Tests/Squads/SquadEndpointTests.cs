using System.Net;
using Halisaha.Api.Tests.Fixtures;

namespace Halisaha.Api.Tests.Squads;

/// <summary>Takım kurma, katılma, yönetme (Karar 42-2, 42-3, 42-8): Ahmet kaptan, Mert üye, Emre yabancı.</summary>
[Collection(ApiCollection.Name)]
public sealed class SquadEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private readonly SquadScene _s = new(fixture);
    private (Guid Id, string Token) _ahmet;
    private (Guid Id, string Token) _mert;
    private (Guid Id, string Token) _emre;
    private Guid _squad;

    public async Task InitializeAsync()
    {
        await _s.StartAsync();
        _ahmet = await _s.PlayerAsync("Ahmet", "Yılmaz");
        _mert = await _s.PlayerAsync("Mert");
        _emre = await _s.PlayerAsync("Emre", "Koç");
        _squad = await _s.CreateSquadAsync(_ahmet.Token);
    }

    public async Task DisposeAsync() => await _s.DisposeAsync();

    [Fact]
    public async Task TheCreatorIsTheCaptain_AndSeesTheTeamInTheTab()
    {
        var mine = (await _s.GetAsync("/api/me/squads", _ahmet.Token)).GetProperty("squads").EnumerateArray().Single();
        Assert.Equal(("Kartallar", "Captain", 1), (
            mine.GetProperty("name").GetString(), mine.GetProperty("myRole").GetString(), mine.GetProperty("memberCount").GetInt32()));
        Assert.Empty((await _s.GetAsync("/api/me/squads", _mert.Token)).GetProperty("squads").EnumerateArray());
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("Bu takım adı yirmi dört karakterden uzun")]
    public async Task ABadName_IsRejected(string name)
    {
        var response = await _s.SendAsync("POST", "/api/squads", _ahmet.Token, new { name, districtId = _s.DistrictId, color = "Blue" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    /// <summary>Bütün uçlar giriş ister; tek istisna bağlantının önizlemesi.</summary>
    [Theory]
    [InlineData("GET", "/api/me/home")]
    [InlineData("GET", "/api/me/squads")]
    [InlineData("POST", "/api/squads")]
    [InlineData("GET", "/api/squads/{0}")]
    [InlineData("PUT", "/api/squads/{0}")]
    [InlineData("POST", "/api/squads/{0}/close")]
    [InlineData("POST", "/api/squads/{0}/leave")]
    [InlineData("DELETE", "/api/squads/{0}/members/{0}")]
    [InlineData("PUT", "/api/squads/{0}/members/{0}/deputy")]
    [InlineData("POST", "/api/squads/{0}/captain")]
    [InlineData("GET", "/api/squads/{0}/link")]
    [InlineData("POST", "/api/squads/{0}/link")]
    [InlineData("DELETE", "/api/squads/{0}/link")]
    [InlineData("POST", "/api/squads/{0}/invitations")]
    [InlineData("DELETE", "/api/squads/{0}/invitations/{0}")]
    [InlineData("POST", "/api/squads/{0}/reports")]
    [InlineData("POST", "/api/me/squad-invitations/{0}/accept")]
    [InlineData("POST", "/api/me/squad-invitations/{0}/reject")]
    [InlineData("POST", "/api/squad-links/x/accept")]
    [InlineData("PUT", "/api/matches/{0}/answer")]
    [InlineData("GET", "/api/matches/{0}/squad-roster")]
    [InlineData("PUT", "/api/matches/{0}/squad-roster")]
    [InlineData("PUT", "/api/matches/{0}/organizer")]
    [InlineData("GET", "/api/admin/squad-reports")]
    [InlineData("POST", "/api/admin/squads/{0}/moderation")]
    public async Task WithoutSignIn_401(string method, string url)
    {
        var response = await _s.SendAsync(method, string.Format(System.Globalization.CultureInfo.InvariantCulture, url, _squad), token: null, method == "GET" ? null : new { });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>Yabancı takımı hiçbir uçtan göremez ve değiştiremez; "yok" ile "senin değil" aynı cevap.</summary>
    [Fact]
    public async Task AStrangerGetsNotFound_Everywhere()
    {
        var team = $"/api/squads/{_squad}";
        var edit = new { name = "Çalıntı", districtId = _s.DistrictId, color = "Red" };
        foreach (var (method, url, body) in new (string, string, object?)[]
                 {
                     ("GET", team, null), ("PUT", team, edit), ("POST", $"{team}/close", null), ("POST", $"{team}/leave", null),
                     ("DELETE", $"{team}/members/{_ahmet.Id}", null), ("PUT", $"{team}/members/{_ahmet.Id}/deputy", new { enabled = true }),
                     ("POST", $"{team}/captain", new { playerId = _emre.Id }), ("GET", $"{team}/link", null), ("POST", $"{team}/link", null),
                     ("DELETE", $"{team}/link", null), ("POST", $"{team}/invitations", new { playerCode = await _s.Scene.CodeOfAsync(_mert.Token) }),
                     ("DELETE", $"{team}/invitations/{Guid.NewGuid()}", null),
                 })
        {
            await _s.FailsAsync(HttpStatusCode.NotFound, "squad.not_found", method, url, _emre.Token, body);
        }
    }

    /// <summary>Üye takımı görür ama yönetemez ve kimsenin Id'sini almaz; yardımcı davet eder ama üye çıkaramaz.</summary>
    [Fact]
    public async Task WhatAMemberAndADeputyMayDo()
    {
        await _s.JoinAsync(_squad, _ahmet.Token, _mert.Token, _emre.Token);
        var team = $"/api/squads/{_squad}";

        var seen = await _s.GetAsync(team, _mert.Token);
        Assert.Equal(["Ahmet Y.", "Mert K.", "Emre K."], seen.GetProperty("members").EnumerateArray().Select(m => m.GetProperty("displayName").GetString()));
        Assert.All(seen.GetProperty("members").EnumerateArray(), m => Assert.Equal(System.Text.Json.JsonValueKind.Null, m.GetProperty("playerId").ValueKind));
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "POST", $"{team}/link", _mert.Token);
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_manager", "GET", $"{team}/link", _mert.Token);
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_captain", "DELETE", $"{team}/members/{_emre.Id}", _mert.Token);

        await _s.OkAsync("PUT", $"{team}/members/{_mert.Id}/deputy", _ahmet.Token, new { enabled = true });
        Assert.Equal(_emre.Id, (await _s.GetAsync(team, _mert.Token)).GetProperty("members").EnumerateArray().Last().GetProperty("playerId").GetGuid());
        await _s.LinkAsync(_squad, _mert.Token);
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_captain", "DELETE", $"{team}/members/{_emre.Id}", _mert.Token);
        await _s.FailsAsync(HttpStatusCode.Forbidden, "squad.not_captain", "POST", $"{team}/close", _mert.Token);
    }

    [Fact]
    public async Task TheLink_ShowsTheTeamWithoutSignIn_JoinsAtOnce_AndTheNewOneReplacesIt()
    {
        var link = await _s.LinkAsync(_squad, _ahmet.Token);

        var anonymous = await _s.SendAsync("GET", $"/api/squad-links/{link}", token: null);
        using (var json = await MatchScenario.ReadJsonAsync(anonymous))
        {
            Assert.Equal(("Kartallar", "Ahmet Y.", 1, false), (
                json.RootElement.GetProperty("name").GetString(), json.RootElement.GetProperty("captainName").GetString(),
                json.RootElement.GetProperty("memberCount").GetInt32(), json.RootElement.GetProperty("isMember").GetBoolean()));
        }

        await _s.OkAsync("POST", $"/api/squad-links/{link}/accept", _mert.Token);
        await _s.OkAsync("POST", $"/api/squad-links/{link}/accept", _mert.Token); // ikinci dokunuş zararsız
        Assert.Contains("SquadMemberJoined", await _s.Scene.NotificationTypesAsync(_ahmet.Token));

        await _s.LinkAsync(_squad, _ahmet.Token);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.link_invalid", "POST", $"/api/squad-links/{link}/accept", _emre.Token);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.link_invalid", "POST", "/api/squad-links/bozuk/accept", _emre.Token);
    }

    [Fact]
    public async Task TheLinkExpiresAfterSevenDays_AndAFriendLinkIsNotATeamLink()
    {
        var link = await _s.LinkAsync(_squad, _ahmet.Token);
        var friend = await _s.SendAsync("POST", "/api/me/friend-link", _ahmet.Token);
        using var json = await MatchScenario.ReadJsonAsync(friend);
        await _s.FailsAsync(
            HttpStatusCode.NotFound, "squad.link_invalid", "POST", $"/api/squad-links/{json.RootElement.GetProperty("token").GetString()}/accept", _mert.Token);

        // Yalnızca önizleme: yedi günde erişim token'ı da dolar.
        _s.Scene.Clock.Advance(TimeSpan.FromDays(7));
        Assert.Equal(HttpStatusCode.NotFound, (await _s.SendAsync("GET", $"/api/squad-links/{link}", token: null)).StatusCode);
    }

    /// <summary>Çıkarılan bağlantıyla dönemez (42-3); yalnızca kişisel davetle.</summary>
    [Fact]
    public async Task ARemovedPlayer_ReturnsOnlyByAPersonalInvitation()
    {
        await _s.JoinAsync(_squad, _ahmet.Token, _mert.Token);
        await _s.OkAsync("DELETE", $"/api/squads/{_squad}/members/{_mert.Id}", _ahmet.Token);
        await _s.FailsAsync(
            HttpStatusCode.Conflict, "squad.removed_before", "POST", $"/api/squad-links/{await _s.LinkAsync(_squad, _ahmet.Token)}/accept", _mert.Token);

        await _s.OkAsync("POST", $"/api/squads/{_squad}/invitations", _ahmet.Token, new { playerCode = await _s.Scene.CodeOfAsync(_mert.Token) });
        var invitation = (await _s.GetAsync("/api/me/squads", _mert.Token)).GetProperty("invitations").EnumerateArray().Single();
        Assert.Equal("Ahmet Y.", invitation.GetProperty("invitedBy").GetString());
        var url = $"/api/me/squad-invitations/{invitation.GetProperty("id").GetGuid()}/accept";
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.invitation_not_found", "POST", url, _emre.Token); // başkasının daveti
        await _s.OkAsync("POST", url, _mert.Token);
        Assert.Single((await _s.GetAsync("/api/me/squads", _mert.Token)).GetProperty("squads").EnumerateArray());
    }

    [Fact]
    public async Task InvitingAStrangerById_IsForbidden_WhetherOrNotHeExists()
    {
        foreach (var id in new[] { _emre.Id, Guid.NewGuid() })
        {
            await _s.FailsAsync(
                HttpStatusCode.Forbidden, "invitation.not_teammate", "POST", $"/api/squads/{_squad}/invitations", _ahmet.Token, new { playerId = id });
        }
    }

    /// <summary>42-8: yöneticinin engellediği katılamaz; sebep söylenmez, bağlantı "geçersiz" görünür.</summary>
    [Fact]
    public async Task SomeoneBlockedByAManager_CannotJoin_AndIsNotToldWhy()
    {
        await _s.OkAsync("POST", "/api/me/blocks", _ahmet.Token, new { userId = _emre.Id });
        var link = await _s.LinkAsync(_squad, _ahmet.Token);

        Assert.Equal(HttpStatusCode.NotFound, (await _s.SendAsync("GET", $"/api/squad-links/{link}", _emre.Token)).StatusCode);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.link_invalid", "POST", $"/api/squad-links/{link}/accept", _emre.Token);
        await _s.FailsAsync(
            HttpStatusCode.Conflict, "squad.invitation_unavailable", "POST", $"/api/squads/{_squad}/invitations", _ahmet.Token,
            new { playerCode = await _s.Scene.CodeOfAsync(_emre.Token) });
    }

    [Fact]
    public async Task TheCaptainMustHandOverBeforeLeaving_AndTheTeamClosesOnlyWithoutUpcomingMatches()
    {
        await _s.JoinAsync(_squad, _ahmet.Token, _mert.Token);
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.captain_cannot_leave", "POST", $"/api/squads/{_squad}/leave", _ahmet.Token);
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad.has_upcoming_match", "POST", $"/api/squads/{_squad}/close", _ahmet.Token);

        await _s.OkAsync("POST", $"/api/squads/{_squad}/captain", _ahmet.Token, new { playerId = _mert.Id });
        await _s.OkAsync("POST", $"/api/squads/{_squad}/leave", _ahmet.Token);
        // Ayrılanın açtığı maç iptal olmaz, yeni kaptana geçer.
        Assert.Equal("Mert K.", (await _s.GetAsync($"/api/matches/{match}", _emre.Token)).GetProperty("organizer").GetProperty("displayName").GetString());
        Assert.Equal(["Mert K."], await _s.RosterAsync(match, _emre.Token));

        await _s.OkAsync("POST", $"/api/matches/{match}/cancel", _mert.Token);
        await _s.OkAsync("POST", $"/api/squads/{_squad}/close", _mert.Token);
        await _s.FailsAsync(HttpStatusCode.NotFound, "squad.not_found", "GET", $"/api/squads/{_squad}", _mert.Token);
    }

    /// <summary>Hesap silinince (42-8): kaptanlık ve maç geçer; önizleme bunu "iptal olacak" diye saymaz.</summary>
    [Fact]
    public async Task DeletingTheCaptainsAccount_KeepsTheTeamAndItsMatch()
    {
        await _s.JoinAsync(_squad, _ahmet.Token, _mert.Token);
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);

        var preview = await _s.GetAsync("/api/me/deletion-preview", _ahmet.Token);
        Assert.Empty(preview.GetProperty("cancelledMatches").EnumerateArray());
        Assert.Equal(match, preview.GetProperty("handedOverMatches").EnumerateArray().Single().GetProperty("matchId").GetGuid());
        Assert.Equal("Kartallar", preview.GetProperty("captainOf").EnumerateArray().Single().GetString());

        await _s.OkAsync("POST", "/api/me/deletion", _ahmet.Token, new { password = "halisaha1" });

        var team = await _s.GetAsync($"/api/squads/{_squad}", _mert.Token);
        Assert.Equal("Captain", team.GetProperty("myRole").GetString());
        Assert.Single(team.GetProperty("members").EnumerateArray());
        var seen = await _s.GetAsync($"/api/matches/{match}", _mert.Token);
        Assert.Equal(("Open", "Organizer"), (seen.GetProperty("state").GetString(), seen.GetProperty("viewer").GetProperty("relation").GetString()));
    }

    /// <summary>Uygunsuz ad (42-8): bildirim → yönetici sıfırlar ya da kapatır; yetkisiz 403, bildirilmemiş takıma dokunulamaz.</summary>
    [Fact]
    public async Task AReportedName_IsResetByTheSiteAdmin_WhoCannotTouchUnreportedTeams()
    {
        var (adminId, _) = await _s.PlayerAsync("Site", "Yöneticisi");
        await fixture.MakeAdminAsync(adminId);
        var admin = await AdminTokenAsync(adminId);
        var moderate = $"/api/admin/squads/{_squad}/moderation";
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad_report.none_open", "POST", moderate, admin, new { action = "ResetName" });

        await _s.OkAsync("POST", $"/api/squads/{_squad}/reports", _emre.Token, new { note = "Küfürlü ad" });
        await _s.FailsAsync(HttpStatusCode.Conflict, "squad_report.already_open", "POST", $"/api/squads/{_squad}/reports", _emre.Token, new { });
        Assert.Equal(HttpStatusCode.Forbidden, (await _s.SendAsync("GET", "/api/admin/squad-reports", _ahmet.Token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _s.SendAsync("POST", moderate, _ahmet.Token, new { action = "Close" })).StatusCode);

        var reported = (await _s.GetAsync("/api/admin/squad-reports", admin)).EnumerateArray().Single(r => r.GetProperty("squadId").GetGuid() == _squad);
        Assert.Equal("Küfürlü ad", reported.GetProperty("reports")[0].GetProperty("note").GetString());

        await _s.OkAsync("POST", moderate, admin, new { action = "ResetName" });
        Assert.NotEqual("Kartallar", (await _s.GetAsync($"/api/squads/{_squad}", _ahmet.Token)).GetProperty("name").GetString());
        Assert.Contains("SquadNameReset", await _s.Scene.NotificationTypesAsync(_ahmet.Token));

        // Yeniden bildirilen takım kapatılır; yaklaşan maçı iptal olur.
        await _s.JoinAsync(_squad, _ahmet.Token, _mert.Token);
        var match = await _s.CreateMatchAsync(_ahmet.Token, _squad);
        await _s.OkAsync("POST", $"/api/squads/{_squad}/reports", _emre.Token, new { });
        await _s.OkAsync("POST", moderate, admin, new { action = "Close" });
        Assert.Equal("Cancelled", (await _s.GetAsync($"/api/matches/{match}", _mert.Token)).GetProperty("state").GetString());
        var log = await _s.GetAsync("/api/admin/actions?group=Members", admin);
        Assert.Equal("SquadClosed", log.GetProperty("items")[0].GetProperty("type").GetString());
    }

    private async Task<string> AdminTokenAsync(Guid userId)
    {
        var email = await _s.Scene.QueryAsync(context => Task.FromResult(context.Users.Single(u => u.Id == userId).Email));
        var response = await _s.SendAsync("POST", "/api/auth/login", token: null, new { email, password = "halisaha1" });
        using var json = await MatchScenario.ReadJsonAsync(response);
        return json.RootElement.GetProperty("accessToken").GetString()!;
    }
}
