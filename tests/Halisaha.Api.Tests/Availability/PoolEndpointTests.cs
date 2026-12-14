using System.Net;
using System.Text.Json;
using Halisaha.Api.Tests.Fixtures;
using Halisaha.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Halisaha.Api.Tests.Availability;

/// <summary>
/// "Müsait" sekmesi ve havuz daveti uçtan uca (Dilim 27, D4–D7, D10), gerçek SQL ile. Havuz il çapında: her test kendi ilinde.
/// Hikâye: Ahmet perşembe akşamı Kadıköy'de kaleci olarak müsait; Mert'in kalecisiz perşembe 20:00 maçı.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class PoolEndpointTests(ApiFixture fixture) : IAsyncLifetime
{
    private const int Thursday = 3; // bugünden 3 gün sonra
    private MatchScenario _scene = null!;

    public Task InitializeAsync()
    {
        _scene = new MatchScenario(fixture);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync() => await _scene.DisposeAsync();

    private sealed record Person(Guid UserId, string Token);

    private async Task<Person> PlayerAsync(string name, int district, string position = "Forward")
    {
        var (id, token) = await _scene.RegisterInAsync(name, district, position);
        return new Person(id, token);
    }

    private async Task<List<JsonElement>> PoolAsync(string token, Guid matchId)
    {
        var response = await _scene.SendAsync("GET", $"/api/matches/{matchId}/pool-suggestions", token);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = await MatchScenario.ReadJsonAsync(response);
        return [.. json.RootElement.EnumerateArray().Select(e => e.Clone())];
    }

    private async Task<List<Guid>> PoolIdsAsync(string token, Guid matchId) =>
        [.. (await PoolAsync(token, matchId)).Select(e => e.GetProperty("playerId").GetGuid())];

    private Task<HttpResponseMessage> InviteFromPoolAsync(string token, Guid matchId, Guid playerId) =>
        _scene.SendAsync("POST", $"/api/matches/{matchId}/invitations", token, new { playerId, source = "Pool" });

    private async Task<(Person Ahmet, Person Mert, Guid Match, (int Home, int Neighbour, int Foreign) Districts)> StoryAsync(int provinceIndex)
    {
        var districts = await _scene.DistrictsAsync(provinceIndex);
        var ahmet = await PlayerAsync("Ahmet", districts.Home, "Goalkeeper");
        var mert = await PlayerAsync("Mert", districts.Home);
        await _scene.SetAvailableAsync(ahmet.Token, [Thursday], ["Evening"], ["Goalkeeper"], [districts.Home]);
        var match = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday, 20));
        return (ahmet, mert, match, districts);
    }

    [Fact]
    public async Task Mert_SeesAhmetRecommended_AsAKeeper_WithNothingElseAboutHim()
    {
        var (ahmet, mert, match, _) = await StoryAsync(provinceIndex: 32);

        var item = Assert.Single(await PoolAsync(mert.Token, match));

        Assert.Equal(ahmet.UserId, item.GetProperty("playerId").GetGuid());
        Assert.Equal("Ahmet Y.", item.GetProperty("displayName").GetString());
        Assert.Equal(["Goalkeeper"], item.GetProperty("positions").EnumerateArray().Select(p => p.GetString()));
        Assert.True(item.GetProperty("recommended").GetBoolean());
        Assert.Equal(["GoalkeeperNeeded"], item.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()));
        // D4: gün, ilçe, görünürlük, seviye, puan yok.
        Assert.Equal(["displayName", "playerId", "positions", "reasons", "recommended"], item.EnumerateObject().Select(p => p.Name).Order());
    }

    [Fact]
    public async Task Ahmet_SeesTheMatch_AtHisAvailableTime()
    {
        var (ahmet, _, match, _) = await StoryAsync(provinceIndex: 34);

        using var json = await MatchScenario.ReadJsonAsync(await _scene.SendAsync("GET", "/api/me/match-suggestions", ahmet.Token));
        var first = json.RootElement.EnumerateArray().First();

        Assert.Equal(match, first.GetProperty("match").GetProperty("id").GetGuid());
        Assert.Equal(["SameDistrict", "Available"], first.GetProperty("reasons").EnumerateArray().Select(r => r.GetString()));
    }

    [Fact]
    public async Task OtherTimesDistrictsAndFilledLines_AreNotInThePool()
    {
        var (ahmet, mert, _, districts) = await StoryAsync(provinceIndex: 36);
        var night = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday, 22));
        var friday = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday + 1, 20));
        var nextDoor = await _scene.CreateMatchAtAsync(mert.Token, districts.Neighbour, _scene.At(Thursday, 19));
        // İki kalesi dolu maç: Selin ve Deniz kaleci.
        var withKeepers = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday, 18));
        foreach (var name in new[] { "Selin", "Deniz" })
        {
            var keeper = await PlayerAsync(name, districts.Home, "Goalkeeper");
            await _scene.JoinAsync(withKeepers, mert.Token, keeper.Token);
        }

        foreach (var match in new[] { night, friday, nextDoor, withKeepers })
        {
            Assert.DoesNotContain(ahmet.UserId, await PoolIdsAsync(mert.Token, match));
        }
    }

    [Fact]
    public async Task KnownOnly_HidesHimFromStrangers_ButNotFromAFriend()
    {
        var districts = await _scene.DistrictsAsync(provinceIndex: 38);
        var ahmet = await PlayerAsync("Ahmet", districts.Home, "Goalkeeper");
        var mert = await PlayerAsync("Mert", districts.Home);
        var emre = await PlayerAsync("Emre", districts.Home);
        await _scene.MakeFriendsAsync(ahmet.Token, emre.Token);
        await _scene.SetAvailableAsync(ahmet.Token, [Thursday], ["Evening"], ["Goalkeeper"], [districts.Home], "KnownOnly");
        var mertsMatch = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday, 20));
        var emresMatch = await _scene.CreateMatchAtAsync(emre.Token, districts.Home, _scene.At(Thursday, 19));

        Assert.Empty(await PoolIdsAsync(mert.Token, mertsMatch));
        Assert.Equal([ahmet.UserId], await PoolIdsAsync(emre.Token, emresMatch));
        await MatchScenario.AssertProblemAsync(await InviteFromPoolAsync(mert.Token, mertsMatch, ahmet.UserId), HttpStatusCode.NotFound, "player.not_found");
    }

    [Fact]
    public async Task ABlock_EitherWay_TakesHimOutOfThePool()
    {
        var (ahmet, mert, match, _) = await StoryAsync(provinceIndex: 40);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/blocks", mert.Token, new { userId = ahmet.UserId })).StatusCode);

        Assert.Empty(await PoolIdsAsync(mert.Token, match));
        await MatchScenario.AssertProblemAsync(await InviteFromPoolAsync(mert.Token, match, ahmet.UserId), HttpStatusCode.NotFound, "player.not_found");
    }

    [Fact]
    public async Task ABlockByThePlayer_AlsoTakesHimOut()
    {
        var (ahmet, mert, match, _) = await StoryAsync(provinceIndex: 58);
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", "/api/me/blocks", ahmet.Token, new { userId = mert.UserId })).StatusCode);

        Assert.Empty(await PoolIdsAsync(mert.Token, match));
    }

    [Fact]
    public async Task InAnotherMatchAtThatTime_HeIsBusy_OnlyForThatDayAndPart()
    {
        var districts = await _scene.DistrictsAsync(provinceIndex: 42);
        var ahmet = await PlayerAsync("Ahmet", districts.Home, "Goalkeeper");
        var mert = await PlayerAsync("Mert", districts.Home);
        var emre = await PlayerAsync("Emre", districts.Home);
        await _scene.SetAvailableAsync(ahmet.Token, [Thursday, Thursday + 1], ["Evening"], ["Goalkeeper"], [districts.Home]);
        var thursday = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday, 20));
        var friday = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday + 1, 20));
        var emres = await _scene.CreateMatchAtAsync(emre.Token, districts.Home, _scene.At(Thursday, 18));

        await _scene.JoinAsync(emres, emre.Token, ahmet.Token);

        Assert.Empty(await PoolIdsAsync(mert.Token, thursday));
        Assert.Equal([ahmet.UserId], await PoolIdsAsync(mert.Token, friday));
    }

    [Fact]
    public async Task OnePoolInvitation_PerOrganizer_In24Hours_AndSevenDaysAfterARejection()
    {
        var (ahmet, mert, thursday, districts) = await StoryAsync(provinceIndex: 44);
        await _scene.SetAvailableAsync(ahmet.Token, [Thursday, Thursday + 1], ["Evening"], ["Goalkeeper"], [districts.Home], repeats: true);
        var friday = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday + 1, 20));

        var created = await InviteFromPoolAsync(mert.Token, thursday, ahmet.UserId);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Guid invitation;
        using (var json = await MatchScenario.ReadJsonAsync(created))
        {
            invitation = json.RootElement.GetProperty("id").GetGuid();
        }

        Assert.Equal(RequestSource.Pool, await _scene.QueryAsync(c => c.MatchRequests.Where(r => r.Id == invitation).Select(r => r.Source).SingleAsync()));
        Assert.Empty(await PoolIdsAsync(mert.Token, thursday)); // bekleyen davet
        Assert.Empty(await PoolIdsAsync(mert.Token, friday)); // 24 saat
        await MatchScenario.AssertProblemAsync(await InviteFromPoolAsync(mert.Token, friday, ahmet.UserId), HttpStatusCode.Conflict, "invitation.pool_limit");

        _scene.Clock.Advance(TimeSpan.FromHours(23));
        Assert.Empty(await PoolIdsAsync(mert.Token, friday));
        _scene.Clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal([ahmet.UserId], await PoolIdsAsync(mert.Token, friday));

        Assert.Equal(HttpStatusCode.NoContent,
            (await _scene.SendAsync("POST", $"/api/matches/{thursday}/requests/{invitation}/reject", ahmet.Token)).StatusCode);
        Assert.Empty(await PoolIdsAsync(mert.Token, friday)); // 7 gün ret
        await MatchScenario.AssertProblemAsync(await InviteFromPoolAsync(mert.Token, friday, ahmet.UserId), HttpStatusCode.NotFound, "player.not_found");
    }

    [Fact]
    public async Task TheLimits_DoNotApplyToAFriend()
    {
        var (ahmet, mert, thursday, districts) = await StoryAsync(provinceIndex: 46);
        await _scene.MakeFriendsAsync(ahmet.Token, mert.Token);
        var thursdayLate = await _scene.CreateMatchAtAsync(mert.Token, districts.Home, _scene.At(Thursday, 19));

        Assert.Equal(HttpStatusCode.Created, (await InviteFromPoolAsync(mert.Token, thursday, ahmet.UserId)).StatusCode);

        Assert.Equal([ahmet.UserId], await PoolIdsAsync(mert.Token, thursdayLate));
        Assert.Equal(HttpStatusCode.Created, (await InviteFromPoolAsync(mert.Token, thursdayLate, ahmet.UserId)).StatusCode);
    }

    [Fact]
    public async Task TheOnlyKeeper_IsRecommendedInTwoMatchesAtMost()
    {
        var districts = await _scene.DistrictsAsync(provinceIndex: 48);
        var ahmet = await PlayerAsync("Ahmet", districts.Home, "Goalkeeper");
        await _scene.SetAvailableAsync(ahmet.Token, [Thursday], ["Evening"], ["Goalkeeper"], [districts.Home]);
        var organizers = new List<(Person Organizer, Guid Match)>();
        foreach (var name in new[] { "Mert", "Emre", "Can" })
        {
            var organizer = await PlayerAsync(name, districts.Home);
            organizers.Add((organizer, await _scene.CreateMatchAtAsync(organizer.Token, districts.Home, _scene.At(Thursday, 20))));
        }

        var rows = new List<JsonElement>();
        foreach (var (organizer, match) in organizers)
        {
            rows.Add(Assert.Single(await PoolAsync(organizer.Token, match)));
        }

        Assert.Equal(2, rows.Count(r => r.GetProperty("recommended").GetBoolean()));
    }

    [Fact]
    public async Task NotAvailableAnyMore_LeavesThePool()
    {
        var (ahmet, mert, match, _) = await StoryAsync(provinceIndex: 50);

        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("DELETE", "/api/me/availability", ahmet.Token)).StatusCode);

        Assert.Empty(await PoolIdsAsync(mert.Token, match));
        await MatchScenario.AssertProblemAsync(await InviteFromPoolAsync(mert.Token, match, ahmet.UserId), HttpStatusCode.NotFound, "player.not_found");
    }

    [Fact]
    public async Task ASuspendedPlayer_IsNotInThePool()
    {
        var (ahmet, mert, match, _) = await StoryAsync(provinceIndex: 56);
        await _scene.QueryAsync(c => c.PlayerProfiles.Where(p => p.UserId == ahmet.UserId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.SuspendedAt, _scene.Clock.GetUtcNow())));

        Assert.Empty(await PoolIdsAsync(mert.Token, match));
    }

    [Fact]
    public async Task OnlyTheOrganizer_OfAnOpenMatch_MayAsk()
    {
        var (ahmet, mert, match, _) = await StoryAsync(provinceIndex: 52);
        var url = $"/api/matches/{match}/pool-suggestions";

        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", url, null), HttpStatusCode.Unauthorized, "auth.unauthenticated");
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", url, ahmet.Token), HttpStatusCode.Forbidden, "match.not_organizer");
        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("GET", $"/api/matches/{Guid.NewGuid()}/pool-suggestions", mert.Token), HttpStatusCode.NotFound, "match.not_found");
        Assert.Equal(HttpStatusCode.NoContent, (await _scene.SendAsync("POST", $"/api/matches/{match}/cancel", mert.Token)).StatusCode);
        await MatchScenario.AssertProblemAsync(await _scene.SendAsync("GET", url, mert.Token), HttpStatusCode.Conflict, "match.not_open");
    }

    [Fact]
    public async Task AStranger_CannotBeInvitedById_WithoutThePoolSource()
    {
        var (ahmet, mert, match, _) = await StoryAsync(provinceIndex: 54);

        await MatchScenario.AssertProblemAsync(
            await _scene.SendAsync("POST", $"/api/matches/{match}/invitations", mert.Token, new { playerId = ahmet.UserId }),
            HttpStatusCode.Forbidden, "invitation.not_teammate");
    }
}
